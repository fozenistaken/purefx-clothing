function Bridge.qbJob(job)
  if not job then return nil end
  return { name = job.name, grade = job.grade and job.grade.level or 0, onDuty = job.onduty == true, boss = job.isboss == true }
end

function Bridge.qbName(p)
  local c = p and p.PlayerData.charinfo or {}
  return ('%s %s'):format(c.firstname or '', c.lastname or ''):match('^%s*(.-)%s*$')
end

function Bridge.qbBusy(data)
  local m = data and data.metadata or {}
  return m.isdead == true or m.inlaststand == true or m.ishandcuffed == true
end

function Bridge.qbInventoryTables()
  return {
    { table = 'players', column = 'inventory', keys = { 'citizenid' }, meta = 'metadata' },
    { table = 'player_vehicles', column = 'trunk', keys = { 'id' }, meta = 'metadata' },
    { table = 'player_vehicles', column = 'glovebox', keys = { 'id' }, meta = 'metadata' },
  }
end

function Bridge.qbClient(core)
  local onLoaded, loaded = Bridge.listeners()
  local onUnloaded, unloaded = Bridge.listeners()
  local onJob, jobChanged = Bridge.listeners()
  RegisterNetEvent('QBCore:Client:OnPlayerLoaded', function() loaded() end)
  RegisterNetEvent('QBCore:Client:OnPlayerUnload', function() unloaded() end)
  RegisterNetEvent('QBCore:Client:OnJobUpdate', function(j) jobChanged(Bridge.qbJob(j)) end)
  return {
    isLoaded = function() return LocalPlayer.state.isLoggedIn == true end,
    onLoaded = onLoaded,
    onUnloaded = onUnloaded,
    onJob = onJob,
    getJob = function()
      local d = core:GetPlayerData()
      return d and Bridge.qbJob(d.job) or nil
    end,
    isBusy = function() return Bridge.qbBusy(core:GetPlayerData()) end,
  }
end
