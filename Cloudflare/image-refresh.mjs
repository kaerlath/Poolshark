export async function refreshIdleImage(container, admin) {
  if (!container.running || !admin || admin.length < 32) return false;
  const current = await container.inspect();
  const wanted = container.images.base;
  if (!current?.image || !wanted || current.image === wanted) return false;

  // The relay stores active games in memory. Only replace the old image once
  // every table is closed and there are no unfinished tournaments.
  const port = container.getTcpPort(8080);
  const get = async (path, authenticated = false) => {
    const response = await port.fetch(new Request("http://container" + path, {
      headers: authenticated ? { Authorization: "Bearer " + admin } : {},
      signal: AbortSignal.timeout(2500)
    }));
    if (!response.ok) { await response.body?.cancel(); throw new Error("Relay status unavailable"); }
    const value = await response.json();
    if (!Array.isArray(value)) throw new Error("Unexpected relay status");
    return value;
  };
  // Listing also retires expired, disconnected public rooms.
  await get("/lobby");
  const tables = await get("/admin/tables", true);
  const tournaments = await get("/tournaments");
  if (tables.length !== 0 || tournaments.some(t => t.finished !== true)) return false;

  await container.destroy();
  return true;
}