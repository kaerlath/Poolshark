const AUTH = /^Bearer [0-9a-f]{48}$/;
const TABLE = /^\/tables\/[0-9a-f]{16}\/ws$/;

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
  if (request.method === "GET" && pathname === "/health")
    return reply({ protocol: "poolshark.v4", scope: "edge", configured: (env.POOLSHARK_ADMIN_KEY?.length ?? 0) >= 32 });

  if (request.method === "POST" && pathname === "/tables") {
    const admin = env.POOLSHARK_ADMIN_KEY;
    if (!admin || admin.length < 32) return reply({ error: "Relay not configured." }, 503);
    if (!await equal(request.headers.get("Authorization"), "Bearer " + admin))
      return reply({ error: "Unauthorized." }, 401);
    // The .NET create endpoint needs no request body. Do not forward arbitrary data.
    const clean = new Request(request.url, {
      method: "POST",
      headers: { Authorization: "Bearer " + admin },
    });
    return env.POOLSHARK_HOST.getByName("private-relay-v1").fetch(clean);
  }

  if ((pathname === "/lobby" && ["GET","POST"].includes(request.method)) ||
      (request.method === "POST" && /^\/lobby\/[0-9a-f]{16}\/join$/.test(pathname))) {
    if (env.POOLSHARK_PUBLIC_LOBBY !== "true") return reply({ error: "Public lobby disabled." },404);
    if (request.method === "POST" && (!request.headers.get("content-type")?.startsWith("application/json") ||
        Number(request.headers.get("content-length")) > 4096)) return reply({ error: "Invalid lobby request." },400);
    return env.POOLSHARK_HOST.getByName("private-relay-v1").fetch(request);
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




