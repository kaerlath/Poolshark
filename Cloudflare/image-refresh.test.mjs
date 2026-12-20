import test from "node:test";
import assert from "node:assert/strict";
import { refreshIdleImage } from "./image-refresh.mjs";

const admin="a".repeat(48);
function mock({running=true,image="old",tables=[],tournaments=[],failPath=null}={}) {
  const calls=[];
  const container={
    running,images:{base:"new"},
    async inspect(){calls.push("inspect");return {image};},
    getTcpPort(port){
      assert.equal(port,8080);
      return {async fetch(request){
        const path=new URL(request.url).pathname;
        calls.push(path);
        if(path===failPath)return new Response(null,{status:503});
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