Bridge.define('framework', 'qbox', {
  version = 'qbx_core 1.24.0',

  server = function()
    local qbx = exports.qbx_core
    local chars = Bridge.characters()
    local impl = chars.fill({ ensureTable = Bridge.oxmysqlTable })

    local function job(src)
      local p = qbx:GetPlayer(src)
      return p and Bridge.qbJob(p.PlayerData.job) or nil
    end

    impl.getJob = job
    impl.getName = function(src) return Bridge.qbName(qbx:GetPlayer(src)) end
    impl.hasJob = function(src, ...) return Bridge.jobFits(job(src), ...) end
    impl.isDown = function(src)
      local p = qbx:GetPlayer(src)
      return Bridge.qbBusy(p and p.PlayerData)
    end
    impl.getMoney = function(src, account) return qbx:GetMoney(src, account) or 0 end
    impl.charge = function(src, account, amount, reason)
      if impl.getMoney(src, account) < amount or not qbx:RemoveMoney(src, account, amount, reason) then return false end
      return { src = src, charId = impl.getCharId(src), account = account, amount = amount, reason = reason }
    end
    impl.refund = function(r, amount)
      return impl.isCurrent(r.src, r.charId) and qbx:AddMoney(r.src, r.account, amount or r.amount, r.reason) == true
    end

    impl.inventoryTables = Bridge.qbInventoryTables

    for src, p in pairs(qbx:GetQBPlayers()) do chars.known(src, p.PlayerData.citizenid) end
    AddEventHandler('QBCore:Server:PlayerLoaded', function(p) chars.enter(p.PlayerData.source, p.PlayerData.citizenid) end)
    AddEventHandler('QBCore:Server:OnPlayerUnload', function(src) chars.leave(src) end)
    AddEventHandler('qbx_core:server:playerLoggedOut', function(src) chars.leave(src) end)
    return impl
  end,

  client = function()
    return Bridge.qbClient(exports.qbx_core)
  end,
})
