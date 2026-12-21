export async function refreshIdleImage(container, admin, expectedBuild) {
  if (!container.running || !admin || admin.length < 32) return false;
  const wanted = container.images.base;
  let current;
  try { current = await container.inspect(); }
  catch (error) {
    if (!expectedBuild) throw error;
  }
  const imageMismatch = Boolean(current?.image && wanted && current.image !== wanted);
  if (!imageMismatch && !expectedBuild) return false;
  const port = container.getTcpPort(8080);
  const get = async (path, authenticated = false) => {
    const response = await port.fetch(new Request("http://container" + path, {
      headers: authenticated ? { Authorization: "Bearer " + admin } : {},
      signal: AbortSignal.timeout(2500)
    }));
    if (!response.ok) { await response.body?.cancel(); throw new Error("Relay status unavailable"); }
    return response.json();
  };
  if (!imageMismatch) {
    if (!expectedBuild) return false;
    const health = await get("/health");
    if (health?.protocol !== "poolshark.v4") throw new Error("Invalid relay health response");
    if (health.build === expectedBuild) return false;
  }

  // Only stop a stale relay after independently checking private and public
  // rooms and unfinished tournaments. A failed status check is not permission
  // to stop the process.
  await get("/lobby");
  const tables = await get("/admin/tables", true);
  const tournaments = await get("/tournaments");
  if (!Array.isArray(tables) || !Array.isArray(tournaments)) throw new Error("Unexpected relay status");
  if (tables.length !== 0 || tournaments.some(t => t.finished !== true)) return false;

  await container.destroy();
  return true;
}