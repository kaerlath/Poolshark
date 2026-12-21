import test from "node:test";
import assert from "node:assert/strict";
import { refreshIdleImage } from "./image-refresh.mjs";

const admin="a".repeat(48);
function mock({running=true,image="old",tables=[],tournaments=[],failPath=null,build="0.23.0.0",inspectError=false}={}) {
  const calls=[];
  const container={
    running,images:{base:"new"},
    async inspect(){calls.push("inspect");if(inspectError)throw new Error("inspect unavailable");return {image};},
    getTcpPort(port){
      assert.equal(port,8080);
      return {async fetch(request){
        const path=new URL(request.url).pathname;
        calls.push(path);
        if(path===failPath)return new Response(null,{status:503});
        if(path==="/health")return Response.json({protocol:"poolshark.v4",build});
        if(path==="/admin/tables"){
          assert.equal(request.headers.get("Authorization"),"Bearer "+admin);
          return Response.json(tables);
        }
        return Response.json(path==="/tournaments"?tournaments:[]);
      }};
    },
    async destroy(){calls.push("destroy");this.running=false;}
  };
  return {container,calls};
}
test("only idle stale images refresh",async()=>{
  const {container,calls}=mock();
  assert.equal(await refreshIdleImage(container,admin),true);
  assert.deepEqual(calls,["inspect","/lobby","/admin/tables","/tournaments","destroy"]);
});
test("current image never stops",async()=>{
  const {container,calls}=mock({image:"new"});
  assert.equal(await refreshIdleImage(container,admin),false);
  assert.deepEqual(calls,["inspect"]);
});
test("active tables or unfinished tournaments defer replacement",async()=>{
  for(const state of [{tables:[{title:"Game"}]},{tournaments:[{finished:false}]}]){
    const {container,calls}=mock(state);
    assert.equal(await refreshIdleImage(container,admin),false);
    assert.equal(calls.includes("destroy"),false);
  }
});
test("stopped, starting, or unverified hosts are never destroyed",async()=>{
  for(const state of [{running:false},{image:""}]){
    const {container,calls}=mock(state);
    assert.equal(await refreshIdleImage(container,admin),false);
    assert.equal(calls.includes("destroy"),false);
  }
  const {container,calls}=mock({failPath:"/admin/tables"});
  await assert.rejects(refreshIdleImage(container,admin));
  assert.equal(calls.includes("destroy"),false);
});
test("same image reference with old build is refreshed only when idle",async()=>{
  for(const state of [{image:"new"},{image:"new",inspectError:true}]){
    const {container,calls}=mock(state);
    assert.equal(await refreshIdleImage(container,admin,"0.23.1.0"),true);
    assert.equal(calls.includes("/health"),true);
    assert.equal(calls.includes("destroy"),true);
  }
  const active=mock({image:"new",tables:[{title:"Private game"}]});
  assert.equal(await refreshIdleImage(active.container,admin,"0.23.1.0"),false);
  assert.equal(active.calls.includes("destroy"),false);
});

test("current build is preserved when image reference matches",async()=>{
  const {container,calls}=mock({image:"new",build:"0.23.1.0"});
  assert.equal(await refreshIdleImage(container,admin,"0.23.1.0"),false);
  assert.deepEqual(calls,["inspect","/health"]);
});
