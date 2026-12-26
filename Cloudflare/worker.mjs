import { DurableObject } from "cloudflare:workers";
import { route } from "./gateway.mjs";
import { refreshIdleImage } from "./image-refresh.mjs";

const PORT = 8080;
const IDLE_MS = 10 * 60_000;

export class PoolsharkHost extends DurableObject {
  starting;
  ready = false;
  monitoring;
  pendingMutations = 0;

  async fetch(request) {
    const mutating = request.method === "POST" || request.method === "DELETE";
    if (mutating) this.pendingMutations++;
    try {
      const path = new URL(request.url).pathname;
      if (request.method === "POST" && ["/ready", "/lobby", "/tables", "/tournaments"].includes(path)
          && this.ctx.container.running && this.pendingMutations === 1) {
        // Serialize the idle check with incoming work so a concurrent create
        // cannot admit a new game just before we replace its container.
        await this.ctx.blockConcurrencyWhile(async () => {
          if (this.pendingMutations !== 1) return;
          try {
            if (await refreshIdleImage(this.ctx.container, this.env.POOLSHARK_ADMIN_KEY, this.env.POOLSHARK_RELAY_BUILD)) {
              this.ready = false;
              console.log({ event: "poolshark.idle_image_refreshed" });
            }
          } catch {
            console.warn({ event: "poolshark.image_refresh_deferred" });
          }
        });
      }
      return await this.forward(request);
    } catch {
      this.ready = false;
      return Response.json({error:"Relay host initialization failed"},{status:503});
    } finally {
      if (mutating) this.pendingMutations--;
    }
  }

  async forward(request) {
    const container = this.ctx.container;
    // An old room cannot still exist after the container stops. Do not wake
    // a paid container for an arbitrary or expired table ticket.
    if (!container.running) {
      const {pathname} = new URL(request.url);
      if (request.method === "GET" && ["/lobby","/admin/tables","/tournaments"].includes(pathname))
        return Response.json([], {headers:{"cache-control":"no-store"}});
      if (request.method === "GET" || pathname.endsWith("/join") || pathname.endsWith("/end") || pathname.endsWith("/cancel") || request.method === "DELETE") {
        console.warn({ event: "poolshark.reconnect_host_stopped" });
        return new Response("Table expired.", { status: 404 });
      }

    }
    if (!container.running) this.ready = false;
    else this.observeExit();
    if (!this.ready) {
      this.starting ??= this.start().finally(() => { this.starting = undefined; });
      try { await this.starting; }
      catch {
        console.error({ event: "poolshark.container_start_failed" });
        return new Response("Poolshark host unavailable.", { status: 503 });
      }
    }

    const url = new URL(request.url);
    url.protocol = "http:";
    url.host = "container";
    const probe = url.pathname === "/ready";
    const forwarded = probe ? new Request("http://container/health") : new Request(url, request);
    forwarded.headers.delete("host");
    try {
      return await container.getTcpPort(PORT).fetch(forwarded);
    } catch {
      this.ready = false;
      console.warn({ event: "poolshark.container_forward_failed" });
      return new Response("Poolshark host unavailable.", { status: 503 });
    }
  }

  observeExit() {
    if (this.monitoring) return;
    this.monitoring = this.ctx.container.monitor()
      .then(() => console.log({ event: "poolshark.container_exited" }))
      .catch((error) => console.error({ event: "poolshark.container_exit_error",
        // Cloudflare creates this error. Preserve only a numeric exit code, if provided.
        ...(Number.isInteger(error?.exitCode) ? { exitCode: error.exitCode } : {}) }))
      .finally(() => { this.ready = false; this.monitoring = undefined; });
    this.ctx.waitUntil(this.monitoring);
  }

  async start() {
    const container = this.ctx.container;
    if (!container.running) {
      const admin = this.env.POOLSHARK_ADMIN_KEY;
      if (!admin || admin.length < 32) throw new Error("Host is not configured.");
      console.log({ event: "poolshark.container_start_requested" });
      container.start({
        image: container.images.base,
        instance: "lite",
        enableInternet: false,
        env: { POOLSHARK_ADMIN_KEY: admin },
      });
    }
    this.observeExit();
    await container.setInactivityTimeout(IDLE_MS);
    const port = container.getTcpPort(PORT);
    for (let attempt = 0; attempt < 40; attempt++) {
      try {
        const response = await port.fetch("http://container/health", { signal: AbortSignal.timeout(650) });
        await response.body?.cancel();
        if (response.ok) { this.ready = true; console.log({ event: "poolshark.container_ready" }); return; }
      } catch {
        // Container process may not have bound the port yet.
      }
      await scheduler.wait(250);
    }
    throw new Error("Host readiness timed out.");
  }
}

export default { async fetch(request,env) {
  try { return await route(request,env); }
  catch (error) {
    console.error({event:"poolshark.gateway_error",type:error?.name});
    return Response.json({error:"Relay gateway unavailable",retryable:error?.retryable===true},{status:503});
  }
} };






