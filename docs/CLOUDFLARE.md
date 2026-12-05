# Deploy Poolshark on Cloudflare

Deploy a separate Worker, poolshark-relay, to the existing kaerlath Workers account. The expected address, if the name is available, is wss://poolshark-relay.kaerlath.workers.dev. The existing 0.3.0 plugin uses this URL unchanged. Do not replace any of the other relay Workers.

The Worker forwards to a Durable Object that runs the existing .NET authority in a Cloudflare Container. This retains the tested physics and rules. Multiple rooms share the container but have separate state and credentials. A stopped or redeployed container loses in-memory rooms and tickets. Reconnect works while the room still exists. Open sockets can keep the container running.

## Deploy

From the extracted source root, with Node and a running Docker engine:

```powershell
npx wrangler@4.141.0 login
npx wrangler@4.141.0 whoami
docker info
npx wrangler@4.141.0 deploy --config wrangler.jsonc
npx wrangler@4.141.0 secret put POOLSHARK_ADMIN_KEY --config wrangler.jsonc
```

Confirm the account in whoami. Workers Paid is required for Containers and usage may be billed. Use a newly generated private secret of at least 32 characters. Don't reuse another relay key or commit it to the project. Room creation is disabled until the secret is configured.

## Verify

From a terminal with the same secret set as POOLSHARK_ADMIN_KEY:

```powershell
$poolsharkUrl = 'https://poolshark-relay.kaerlath.workers.dev'
Invoke-RestMethod "$poolsharkUrl/health"
dotnet run --project Checks -c Release -- relay $poolsharkUrl $env:POOLSHARK_ADMIN_KEY
```

Health should show configured true. It verifies only the edge, not the container. The socket check creates disposable rooms and verifies seats, spectator access, reconnect and matching final frames. To create a separate test table and get the three tickets:

```powershell
Invoke-RestMethod "$poolsharkUrl/tables" -Method Post -Headers @{
    Authorization = "Bearer $env:POOLSHARK_ADMIN_KEY"
}
```

Enter the returned table ID, WSS URL and the appropriate ticket in the plugin. Weather a break on both clients and reconnect one seat mid-shot before treating it as ready.

Local Node gateway tests pass. Wrangler recognized the container configuration but refused to build even in dry-run mode because Docker could not be launched. Its saved Cloudflare login expired. The image build, public deployment and live WebSockets remain unverified.

Platform docs:
- https://developers.cloudflare.com/containers/get-started/
- https://developers.cloudflare.com/containers/examples/websocket/
- https://developers.cloudflare.com/containers/platform/pricing/
