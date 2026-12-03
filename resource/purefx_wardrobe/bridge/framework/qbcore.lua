Bridge.define('framework', 'qbcore', {
  version = 'qb-core 1.3.0',

  server = function()
    local qb = exports['qb-core']
    local chars = Bridge.characters()
    local impl = chars.fill({ ensureTable = Bridge.oxmysqlTable })

    local function job(src)
      local p = qb:GetPlayer(src)
      return p and Bridge.qbJob(p.PlayerData.job) or nil
    end

    impl.getJob = job
    impl.getName = function(src) return Bridge.qbName(qb:GetPlayer(src)) end
    impl.hasJob = function(src, ...) return Bridge.jobFits(job(src), ...) end
    impl.isDown = function(src)
      local p = qb:GetPlayer(src)
      return Bridge.qbBusy(p and p.PlayerData)
    end
    impl.getMoney = function(src, account)
      local p = qb:GetPlayer(src)
      return p and p.PlayerData.money[account] or 0
    end
    impl.charge = function(src, account, amount, reason)
      local p = qb:GetPlayer(src)
      if not p or impl.getMoney(src, account) < amount or p.Functions.RemoveMoney(account, amount, reason) ~= true then return false end
      return { src = src, charId = impl.getCharId(src), account = account, amount = amount, reason = reason }
    end
    impl.refund = function(r, amount)
      local p = qb:GetPlayerByCitizenId(r.charId)
      return p ~= nil and p.Functions.AddMoney(r.account, amount or r.amount, r.reason) == true
    end

    impl.inventoryTables = Bridge.qbInventoryTables

    for _, src in ipairs(qb:GetPlayers()) do
      local p = qb:GetPlayer(src)
      if p then chars.known(src, p.PlayerData.citizenid) end
    end
    AddEventHandler('QBCore:Server:PlayerLoaded', function(p) chars.enter(p.PlayerData.source, p.PlayerData.citizenid) end)
    AddEventHandler('QBCore:Server:OnPlayerUnload', function(src) chars.leave(src) end)
    return impl
  end,

  client = function()
    return Bridge.qbClient(exports['qb-core'])
  end,
})
