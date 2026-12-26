import test from "node:test";
import assert from "node:assert/strict";
import { route } from "./gateway.mjs";

const root = "https://poolshark-relay.kaerlath.workers.dev";
const secret = "a".repeat(48);
const validTicket = "b".repeat(48);
const table = "/tables/0123456789abcdef/ws";
const incoming = (path, options) => new Request(root + path, options);
const setup = () => {
  const forwarded = [];
  const response = new Response("unchanged");
  const env = {
    POOLSHARK_ADMIN_KEY: secret,
    POOLSHARK_HOST: { getByName(name) {
      assert.equal(name, "private-relay-v1");
      return { fetch(request) { forwarded.push(request); return response; } };
    } },
  };
  return { forwarded, response, env };
};
test("edge health and unknown paths do not wake the host", async () => {
  const { env, forwarded } = setup();
  const health = await route(incoming("/health"), env);
  assert.deepEqual(await health.json(), { protocol:"poolshark.v4", scope:"edge", configured:true });
  assert.equal((await route(incoming("/other"), env)).status, 404);
  assert.equal(forwarded.length, 0);
});
test("create requires the admin secret and does not forward a request body", async () => {
  const { env, forwarded, response } = setup();
  const post = (token) => incoming("/tables", { method:"POST", headers:{ Authorization:"Bearer "+token }, body:"unused" });
  assert.equal((await route(post(validTicket), env)).status, 401);
  assert.equal((await route(post(secret), { ...env, POOLSHARK_ADMIN_KEY:undefined })).status, 503);
  assert.equal(await route(post(secret), env), response);
  assert.equal(forwarded.length, 1);
  assert.equal(forwarded[0].body, null);
});
test("only ticketed upgrades for the Poolshark protocol reach the container", async () => {
  const { env, forwarded, response } = setup();
  const headers = { Upgrade:"websocket", "Sec-WebSocket-Protocol":"poolshark.v4" };
  assert.equal((await route(incoming(table), env)).status, 400);
  assert.equal((await route(incoming(table, { headers }), env)).status, 401);
  const request = incoming(table, { headers:{ ...headers, Authorization:"Bearer "+validTicket } });
  assert.equal(await route(request, env), response);
  assert.deepEqual(forwarded, [request]);
});

test("public lobby can be enabled and exposes only the allowlisted routes", async () => {
  const { env, forwarded } = setup();
  assert.equal((await route(incoming("/lobby"), env)).status,404);
  const publicEnv={...env,POOLSHARK_PUBLIC_LOBBY:"true"};
  assert.equal((await route(incoming("/lobby"), publicEnv)).status,200);
  assert.equal((await route(incoming("/lobby/deadbeefdeadbeef/join",{method:"POST"}),publicEnv)).status,400);
  assert.equal((await route(incoming("/lobby/0123456789abcdef/join",{
    method:"POST",headers:{"content-type":"application/json"},body:'{"name":"Guest"}',
  }),publicEnv)).status,200);
  assert.equal(forwarded.length,2);
});




test("operator routes require admin authentication and preserve explicit force", async () => {
  const {env,forwarded,response}=setup();
  const seat="/admin/tables/0123456789abcdef/seats/1";
  assert.equal((await route(incoming("/admin/tables"),env)).status,401);
  assert.equal((await route(incoming(seat,{method:"DELETE",headers:{Authorization:"Bearer "+validTicket}}),env)).status,401);
  const headers={Authorization:"Bearer "+secret};
  assert.equal(await route(incoming("/admin/tables",{headers}),env),response);
  assert.equal(forwarded[0].method,"GET");
  assert.equal(await route(incoming(seat+"?force=true",{method:"DELETE",headers}),env),response);
  assert.equal(forwarded[1].method,"DELETE");
  assert.equal(new URL(forwarded[1].url).search,"?force=true");
  assert.equal((await route(incoming(seat.replace("/1","/4"),{method:"DELETE",headers}),env)).status,404);
});

test("owner table-end requests are scoped to an authenticated guest ticket", async () => {
  const {env,forwarded,response}=setup();
  const target="/lobby/0123456789abcdef/end";
  assert.equal((await route(incoming(target,{method:"POST"}),env)).status,401);
  assert.equal((await route(incoming(target,{method:"GET"}),env)).status,404);
  const headers={Authorization:"Bearer "+validTicket};
  assert.equal(await route(incoming(target,{method:"POST",headers,body:"unneeded"}),env),response);
  assert.equal(forwarded[0].method,"POST");
  assert.equal(forwarded[0].headers.get("Authorization"),"Bearer "+validTicket);
  assert.equal(forwarded[0].body,null);
});

test("tournament routes are allowlisted and organizer cancellation requires a ticket", async () => {
  const { env, forwarded, response }=setup();
  const publicEnv={...env,POOLSHARK_PUBLIC_LOBBY:"true"};
  const event="/tournaments/0123456789abcdef";
  assert.equal((await route(incoming("/tournaments"),env)).status,404);
  assert.equal(await route(incoming(event),publicEnv),response);
  assert.equal(await route(incoming(event+"/join",{method:"POST",headers:{"content-type":"application/json"},body:'{"name":"Player"}'}),publicEnv),response);
  assert.equal((await route(incoming(event+"/cancel",{method:"POST"}),publicEnv)).status,401);
  assert.equal((await route(incoming(event+"/other",{method:"POST"}),publicEnv)).status,404);
  assert.equal(await route(incoming(event+"/cancel",{method:"POST",headers:{Authorization:"Bearer "+validTicket},body:"not forwarded"}),publicEnv),response);
  assert.equal(forwarded.at(-1).body,null);
});

test("heartbeat reaches the running relay only with a valid-shaped ticket", async ()=>{
  const {env,forwarded,response}=setup();
  const path="/tables/0123456789abcdef/heartbeat";
  assert.equal((await route(incoming(path),env)).status,401);
  assert.equal(await route(incoming(path,{headers:{Authorization:"Bearer "+validTicket}}),env),response);
  assert.equal(forwarded.length,1);
  assert.equal(forwarded[0].headers.get("Authorization"),"Bearer "+validTicket);
});

test("readiness sends an empty POST without credentials to the public host", async()=>{
  const {env,forwarded}=setup();
  const req=incoming("/ready",{method:"POST",headers:{Authorization:"test"},body:"ignored"});
  assert.equal((await route(req,env)).status,404);
  await route(req,{...env,POOLSHARK_PUBLIC_LOBBY:"true"});
  assert.equal(forwarded.length,1);
  assert.equal(forwarded[0].method,"POST");
  assert.equal(forwarded[0].headers.has("Authorization"),false);
  assert.equal(forwarded[0].body,null);
});
