# Poolshark 0.4 tester release

Poolshark now includes a browsable public lobby, with Create, Join as player, and Spectate in the plugin. The relay issues a unique guest ID and a private seat ticket. Character Name @ Home World is suggested from the active character and can be edited before joining. It is not verified identity. Public listings show room title and seat/viewer counts, not guest names or credentials. Joined guests can see the seated display names. The existing manual private-table path remains under Custom relay or access token.

A table has two reserved player seats, with up to 18 guest admissions including those seats. The prototype relay admits up to 32 total rooms. These are configured limits, not a load-test result. A guest keeps their assigned seat for reconnecting while the room exists. An empty public room is eligible for cleanup after 15 minutes. Containers still keep match state in memory and redeploys or stops can expire all rooms.

## Deploy the lobby first

From this extracted source directory, using the terminal with working Docker and Cloudflare login:

```powershell
$wrangler = "$env:USERPROFILE\Documents\Codex\EventHorizon\relay\cloudflare\node_modules\.bin\wrangler.cmd"
& $wrangler deploy --config .\wrangler.jsonc
Invoke-RestMethod 'https://poolshark-relay.kaerlath.workers.dev/lobby'
```

The intended relay is still poolshark-relay. Redeploy between test games. Check that GET /lobby returns a JSON list and then create a table, join it on a separate client, and connect a spectator. Also create a second table and confirm that both matches progress independently.

## Publish the custom Dalamud repository

The intended GitHub repository is kaerlath/Poolshark on main. The repo.json targets exactly that owner, repository, v0.4.0 release tag and Poolshark-0.4.0.zip asset name. It is not usable until both the repository and asset are public. This is a custom repository, not the official Dalamud catalog. The GitHub release can be marked prerelease without hiding the plugin from testers who add this custom repository.

Authenticate in your own terminal with gh auth login -h github.com, then confirm gh api user --jq .login prints kaerlath. If no repo exists yet, initialize this extracted source folder and publish it:

```powershell
git init -b main
git add .
git commit -m "Publish Poolshark 0.4 tester source"
gh repo create kaerlath/Poolshark --public --source . --remote origin --push
```

If the repository already exists, inspect it first and merge the source normally. Do not overwrite an existing repository or force push. Run this next, substituting the actual downloaded ZIP path while preserving the filename:

```powershell
gh release create v0.4.0 'C:\path\to\Poolshark-0.4.0.zip' --repo kaerlath/Poolshark --target main --title 'Poolshark 0.4.0 tester build' --prerelease --notes 'Public lobby, guest identities, and on-demand eight-ball tables.'
```

Tester custom-repository URL after publication:
https://raw.githubusercontent.com/kaerlath/Poolshark/main/repo.json

Paste it into Dalamud Settings under Experimental custom plugin repositories. Confirm that the URL returns a JSON array and the install download link returns the ZIP, then load and test Poolshark in-game. If a dev build is already loaded, unload it and remove its dev location before installing this copy to avoid duplicate slash commands.

Dalamud custom repository documentation: https://dalamud.dev/plugin-publishing/custom-repositories/
