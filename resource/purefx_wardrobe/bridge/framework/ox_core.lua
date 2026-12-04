local CASH, BOSS = 'money', { owner = true, manager = true }

local function jobOf(found, active)
  if type(found) ~= 'table' or not found[1] then return nil end
  local name, grade = found[1], tonumber(found[2]) or 0
  local group = GlobalState['group.' .. name] or {}
  local roles = group.accountRoles or {}
  local role = roles[tostring(grade)] or roles[grade]
  return { name = name, grade = grade, onDuty = active == name, boss = BOSS[role] == true }
end

Bridge.define('framework', 'ox_core', {
  version = 'ox_core 1.5.14',

  server = function()
    local core, inv = exports.ox_core, exports.ox_inventory
    local chars = Bridge.characters()
    local impl = chars.fill({ ensureTable = Bridge.oxmysqlTable })

    local function job(src) return jobOf(core:CallPlayer(src, 'getGroupByType', 'job'), core:CallPlayer(src, 'get', 'activeGroup')) end

    local function account(charId)
      local a = charId and core:GetCharacterAccount(tonumber(charId))
      return a and a.accountId or nil
    end

    impl.getJob = function(src)
      if not core:GetPlayer(src) then return nil end
      return job(src)
    end
    impl.getName = function(src)
      local name = core:GetPlayer(src) and core:CallPlayer(src, 'get', 'name')
      return type(name) == 'string' and name or ''
    end
    impl.hasJob = function(src, name, minGrade, onDutyOnly)
      if not core:GetPlayer(src) then return false end
      local grade = core:CallPlayer(src, 'getGroup', name)
      grade = tonumber(grade)
      if not grade or grade < (minGrade or 0) then return false end
      return not onDutyOnly or core:CallPlayer(src, 'get', 'activeGroup') == name
    end
    impl.isDown = function(src) return Player(src).state.isDead == true end
    impl.getMoney = function(src, kind)
      if kind == 'cash' then return inv:GetItemCount(src, CASH) or 0 end
      if kind ~= 'bank' then return 0 end
      local id = account(impl.getCharId(src))
      local balance = id and core:CallAccount(id, 'get', 'balance')
      return tonumber(balance) or 0
    end
    impl.charge = function(src, kind, amount, reason)
      local charId = impl.getCharId(src)
      if not charId or amount < 0 or (kind ~= 'cash' and kind ~= 'bank') then return false end
      if amount > 0 then
        if kind == 'cash' then
          if impl.getMoney(src, 'cash') < amount or inv:RemoveItem(src, CASH, amount) ~= true then return false end
        else
          local id = account(charId)
          local r = id and core:CallAccount(id, 'removeBalance', { amount = amount, message = reason })
          if not (type(r) == 'table' and r.success) then return false end
        end
      end
      return { src = src, charId = charId, account = kind, amount = amount, reason = reason }
    end
    impl.refund = function(r, amount)
      amount = amount or r.amount
      if amount == 0 then return true end
      if r.account == 'cash' then return impl.isCurrent(r.src, r.charId) and inv:AddItem(r.src, CASH, amount) == true end
      local id = account(r.charId)
      local done = id and core:CallAccount(id, 'addBalance', { amount = amount, message = r.reason })
      return type(done) == 'table' and done.success == true
    end

    impl.inventoryTables = function()
      return {
        { table = 'character_inventory', column = 'inventory', keys = { 'charid' }, meta = 'metadata' },
        { table = 'vehicles', column = 'trunk', keys = { 'id' }, meta = 'metadata' },
        { table = 'vehicles', column = 'glovebox', keys = { 'id' }, meta = 'metadata' },
      }
    end

    for _, p in ipairs(core:GetPlayers() or {}) do
      if p.charId then chars.known(p.source, p.charId) end
    end
    AddEventHandler('ox:playerLoaded', function(src, _, charId) chars.enter(src, charId) end)
    AddEventHandler('ox:playerLogout', function(src) chars.leave(src) end)
    return impl
  end,

  client = function()
    local core = exports.ox_core
    local onLoaded, loaded = Bridge.listeners()
    local onUnloaded, unloaded = Bridge.listeners()
    local onJob, jobChanged = Bridge.listeners()
    local me = core:GetPlayer()
    local isIn = type(me) == 'table' and me.charId ~= nil

    local function job() return jobOf(core:CallPlayer('getGroupByType', 'job'), core:CallPlayer('get', 'activeGroup')) end

    AddEventHandler('ox:playerLoaded', function()
      isIn = true
      loaded()
    end)
    AddEventHandler('ox:playerLogout', function()
      isIn = false
      unloaded()
    end)
    RegisterNetEvent('ox:setGroup', function()
      Wait(0)
      jobChanged(job())
    end)
    AddEventHandler('ox:player:activeGroup', function()
      if GetInvokingResource() == 'ox_core' then jobChanged(job()) end
    end)

    return {
      isLoaded = function() return isIn end,
      onLoaded = onLoaded,
      onUnloaded = onUnloaded,
      onJob = onJob,
      getJob = job,
      isBusy = function() return LocalPlayer.state.isDead == true or IsPedCuffed(PlayerPedId()) end,
    }
  end,
})
