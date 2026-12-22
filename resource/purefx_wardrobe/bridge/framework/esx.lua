local ACCOUNT = { cash = 'money' }
local ADD_SAVED = 'UPDATE `users` SET `accounts` = JSON_SET(`accounts`, ?, COALESCE(JSON_EXTRACT(`accounts`, ?), 0) + ?) WHERE `identifier` = ?'

local function jobOf(job)
  return job and { name = job.name, grade = job.grade or 0, onDuty = job.onDuty ~= false, boss = job.grade_name == 'boss' } or nil
end

Bridge.define('framework', 'esx', {
  version = 'es_extended 1.16.4',

  server = function()
    local ESX = exports.es_extended:getSharedObject()
    local chars = Bridge.characters()
    local impl = chars.fill({ ensureTable = Bridge.oxmysqlTable })

    local function job(src)
      local p = ESX.GetPlayerFromId(src)
      return p and jobOf(p.getJob()) or nil
    end

    impl.getJob = job
    impl.getName = function(src)
      local p = ESX.GetPlayerFromId(src)
      return p and p.getName() or ''
    end
    impl.hasJob = function(src, ...) return Bridge.jobFits(job(src), ...) end
    impl.isDown = function(src) return GetEntityHealth(GetPlayerPed(src)) <= 0 end
    impl.getMoney = function(src, account)
      local p = ESX.GetPlayerFromId(src)
      local a = p and p.getAccount(ACCOUNT[account] or account)
      return a and a.money or 0
    end
    local function change(p, method, name, amount, reason)
      local function held()
        local a = p.getAccount(name)
        return a and a.money or 0
      end
      local before = held()
      local done = p[method](name, amount, reason)
      if done == nil then return held() ~= before end
      return done ~= false
    end

    impl.charge = function(src, account, amount, reason)
      local p = ESX.GetPlayerFromId(src)
      if not p or amount < 0 or impl.getMoney(src, account) < amount then return false end
      if amount > 0 and not change(p, 'removeAccountMoney', ACCOUNT[account] or account, amount, reason) then return false end
      return { src = src, charId = impl.getCharId(src), account = account, amount = amount, reason = reason }
    end
    impl.refund = function(r, amount)
      amount = amount or r.amount
      if amount == 0 then return true end
      local name = ACCOUNT[r.account] or r.account
      local p = ESX.GetPlayerFromIdentifier(r.charId)
      if p then return change(p, 'addAccountMoney', name, amount, r.reason) end
      local path = '$.' .. name
      return MySQL.update.await(ADD_SAVED, { path, path, amount, r.charId }) == 1
    end

    impl.inventoryTables = function()
      return {
        { table = 'users', column = 'inventory', keys = { 'identifier' }, meta = 'metadata' },
        { table = 'owned_vehicles', column = 'trunk', keys = { 'plate' }, meta = 'metadata' },
        { table = 'owned_vehicles', column = 'glovebox', keys = { 'plate' }, meta = 'metadata' },
      }
    end

    for _, p in ipairs(ESX.GetExtendedPlayers()) do chars.known(p.source, p.identifier) end
    AddEventHandler('esx:playerLoaded', function(src, p) chars.enter(src, p.identifier) end)
    AddEventHandler('esx:playerDropped', function(src) chars.leave(src) end)
    return impl
  end,

  client = function()
    local ESX = exports.es_extended:getSharedObject()
    local onLoaded, loaded = Bridge.listeners()
    local onUnloaded, unloaded = Bridge.listeners()
    local onJob, jobChanged = Bridge.listeners()
    RegisterNetEvent('esx:playerLoaded', function() loaded() end)
    RegisterNetEvent('esx:onPlayerLogout', function() unloaded() end)
    RegisterNetEvent('esx:setJob', function(j) jobChanged(jobOf(j)) end)
    return {
      isLoaded = function() return ESX.IsPlayerLoaded() == true end,
      onLoaded = onLoaded,
      onUnloaded = onUnloaded,
      onJob = onJob,
      getJob = function()
        local d = ESX.GetPlayerData()
        return d and jobOf(d.job) or nil
      end,
      isBusy = function()
        local d = ESX.GetPlayerData()
        return d ~= nil and d.dead == true or IsPedCuffed(PlayerPedId())
      end,
    }
  end,
})
