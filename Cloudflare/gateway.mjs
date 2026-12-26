const AUTH = /^Bearer [0-9a-f]{48}$/;
const ADMIN_DELETE = /^\/admin\/tables\/[0-9a-f]{16}(?:\/seats\/[0-3])?$/;
const TABLE = /^\/tables\/[0-9a-f]{16}\/ws$/;
const HEARTBEAT = /^\/tables\/[0-9a-f]{16}\/heartbeat$/;
const EVENT = /^\/tournaments\/[0-9a-f]{16}$/;
const EVENT_JOIN = /^\/tournaments\/[0-9a-f]{16}\/join$/;
const EVENT_CANCEL = /^\/tournaments\/[0-9a-f]{16}\/cancel$/;

function reply(body, status = 200) {
  return new Response(JSON.stringify(body), {
    status,
    headers: { "content-type": "application/json", "cache-control": "no-store" },
  });
}

async function equal(a, b) {
  if (!a || a.length > 256) return false;
  const encode = new TextEncoder();
  const [x, y] = await Promise.all([a, b].map(s => crypto.subtle.digest("SHA-256", encode.encode(s))));
  const left = new Uint8Array(x);
  const right = new Uint8Array(y);
  let diff = 0;
  for (let i = 0; i < left.length; i++) diff |= left[i] ^ right[i];
  return diff === 0;
}

export async function route(request, env) {
  const { pathname } = new URL(request.url);
  if (request.method === "POST" && pathname === "/ready" && env.POOLSHARK_PUBLIC_LOBBY === "true")
    return env.POOLSHARK_HOST.getByName("private-relay-v1").fetch(new Request(request.url,{method:"POST"}));
  if (request.method === "GET" && pathname === "/health")
    return reply({ protocol: "poolshark.v4", scope: "edge", configured: (env.POOLSHARK_ADMIN_KEY?.length ?? 0) >= 32 });

  if ((request.method === "POST" && pathname === "/tables") ||
      (request.method === "GET" && pathname === "/admin/tables") ||
      (request.method === "DELETE" && ADMIN_DELETE.test(pathname))) {
    const admin = env.POOLSHARK_ADMIN_KEY;
    if (!admin || admin.length < 32) return reply({ error: "Relay not configured." }, 503);
    if (!await equal(request.headers.get("Authorization"), "Bearer " + admin))
      return reply({ error: "Unauthorized." }, 401);
    // The .NET create endpoint needs no request body. Do not forward arbitrary data.
    const clean = new Request(request.url, {
      method: request.method,
      headers: { Authorization: "Bearer " + admin },
    });
    return env.POOLSHARK_HOST.getByName("private-relay-v1").fetch(clean);
  }

  if (request.method === "POST" && /^\/lobby\/[0-9a-f]{16}\/end$/.test(pathname)) {
    const ticket = request.headers.get("Authorization") ?? "";
    if (!AUTH.test(ticket)) return reply({ error: "A table ticket is required." }, 401);
    const clean = new Request(request.url, { method: "POST",
      headers: { Authorization: ticket, "CF-Connecting-IP": request.headers.get("CF-Connecting-IP") ?? "local" } });
    return env.POOLSHARK_HOST.getByName("private-relay-v1").fetch(clean);
  }

  if (request.method === "POST" && EVENT_CANCEL.test(pathname)) {
    if (env.POOLSHARK_PUBLIC_LOBBY !== "true") return reply({ error: "Public lobby disabled." },404);
    const ticket=request.headers.get("Authorization") ?? "";
    if (!AUTH.test(ticket)) return reply({ error: "An organizer ticket is required." },401);
    return env.POOLSHARK_HOST.getByName("private-relay-v1").fetch(new Request(request.url,{
      method:"POST",headers:{Authorization:ticket,"CF-Connecting-IP":request.headers.get("CF-Connecting-IP") ?? "local"}
    }));
  }

  if ((["/lobby","/tournaments"].includes(pathname) && ["GET","POST"].includes(request.method)) ||
      (request.method === "GET" && EVENT.test(pathname)) ||
      (request.method === "POST" && (EVENT_JOIN.test(pathname)||/^\/lobby\/[0-9a-f]{16}\/join$/.test(pathname)))) {
    if (env.POOLSHARK_PUBLIC_LOBBY !== "true") return reply({ error: "Public lobby disabled." },404);
    if (request.method === "POST" && (!request.headers.get("content-type")?.startsWith("application/json") ||
        Number(request.headers.get("content-length")) > 4096)) return reply({ error: "Invalid lobby request." },400);
    return env.POOLSHARK_HOST.getByName("private-relay-v1").fetch(request);
  }

  if (request.method === "GET" && HEARTBEAT.test(pathname)) {
    const ticket = request.headers.get("Authorization") ?? "";
    if (!AUTH.test(ticket)) return reply({ error: "A table ticket is required." }, 401);
    return env.POOLSHARK_HOST.getByName("private-relay-v1").fetch(
      new Request(request.url, { headers: { Authorization: ticket } }));
  }

  if (request.method === "GET" && TABLE.test(pathname)) {
    const protocols = (request.headers.get("Sec-WebSocket-Protocol") ?? "").split(",").map(x => x.trim());
    if (request.headers.get("Upgrade")?.toLowerCase() !== "websocket" || !protocols.includes("poolshark.v4"))
      return reply({ error: "Poolshark WebSocket upgrade required." }, 400);
    if (!AUTH.test(request.headers.get("Authorization") ?? ""))
      return reply({ error: "A table ticket is required." }, 401);
    // Return the downstream response as-is. Reconstructing it would lose the upgrade.
    return env.POOLSHARK_HOST.getByName("private-relay-v1").fetch(request);
  }
  return reply({ error: "Not found." }, 404);
}






