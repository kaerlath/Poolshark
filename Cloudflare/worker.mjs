import { DurableObject } from "cloudflare:workers";
import { route } from "./gateway.mjs";

const PORT = 8080;
const IDLE_MS = 10 * 60_000;

export class PoolsharkHost extends DurableObject {
  starting;
  ready = false;

  async fetch(request) {
    const container = this.ctx.container;
    // An old room cannot still exist after the container stops. Do not wake
    // a paid container for an arbitrary or expired table ticket.
    if (!container.running) {
      const {pathname} = new URL(request.url);
      if (request.method === "GET" && pathname === "/lobby")
        return Response.json([], {headers:{"cache-control":"no-store"}});
      if (request.method === "GET" || pathname.endsWith("/join"))
        return new Response("Table expired.", { status: 404 });
    }
    if (!container.running) this.ready = false;
    if (!this.ready) {
      this.starting ??= this.start().finally(() => { this.starting = undefined; });
      try { await this.starting; }
      catch { return new Response("Poolshark host unavailable.", { status: 503 }); }
    }

    const url = new URL(request.url);
    url.protocol = "http:";
    url.host = "container";
    const forwarded = new Request(url, request);
    forwarded.headers.delete("host");
    try {
      return await container.getTcpPort(PORT).fetch(forwarded);
    } catch {
      this.ready = false;
      return new Response("Poolshark host unavailable.", { status: 503 });
    }
  }

  async start() {
    const container = this.ctx.container;
    if (!container.running) {
      const admin = this.env.POOLSHARK_ADMIN_KEY;
      if (!admin || admin.length < 32) throw new Error("Host is not configured.");
      container.start({
        image: container.images.base,
        instance: "lite",
        enableInternet: false,
        env: { POOLSHARK_ADMIN_KEY: admin },
      });
    }
    await container.setInactivityTimeout(IDLE_MS);
    const port = container.getTcpPort(PORT);
    for (let attempt = 0; attempt < 40; attempt++) {
      try {
        const response = await port.fetch("http://container/health", { signal: AbortSignal.timeout(650) });
        await response.body?.cancel();
        if (response.ok) { this.ready = true; return; }
      } catch {
        // Container process may not have bound the port yet.
      }
      await scheduler.wait(250);
    }
    throw new Error("Host readiness timed out.");
  }
}

export default { fetch: route };


