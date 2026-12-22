local H = require('harness')

local function data(src, id, over)
  local d = { source = src, identifier = id, job = { name = 'police', grade = 2, onDuty = true }, accounts = { money = 100, bank = 50 } }
  for k, v in pairs(over or {}) do d[k] = v end
  return d
end

local function server(people, changed)
  local log = {}
  local function player(d)
    if not d then return nil end
    local function move(sign)
      return function(account, n, why)
        log[#log + 1] = { sign > 0 and 'add' or 'remove', d.identifier, account, n, why }
        if n <= 0 or not d.accounts[account] then error('Tried To Set Account', 0) end
        if d.accounts[account] + sign * n < 0 then return false end
        d.accounts[account] = d.accounts[account] + sign * n
        return true
      end
    end
    return { source = d.source, identifier = d.identifier, removeAccountMoney = move(-1), addAccountMoney = move(1),
      getJob = function() return d.job end,
      getName = function() return 'Dee Novak' end,
      getAccount = function(name) return d.accounts[name] and { name = name, money = d.accounts[name] } or nil end }
  end
  local ESX = {
    GetExtendedPlayers = function()
      local out = {}
      for _, d in pairs(people) do out[#out + 1] = player(d) end
      return out
    end,
    GetPlayerFromId = function(src) return player(people[src]) end,
    GetPlayerFromIdentifier = function(id)
      for _, d in pairs(people) do if d.identifier == id then return player(d) end end
    end,
  }
  local e = H.new({
    exports = { es_extended = { getSharedObject = function() return ESX end } },
    globals = { IsPlayerAceAllowed = function(src, ace) return src == 9 and ace == 'purefx.admin' end,
      MySQL = { query = { await = function(q) log[#log + 1] = { 'sql', q } return {} end },
        update = { await = function(q, v) log[#log + 1] = { 'update', q, v } return changed or 0 end } } },
  })
  e.Config = { AdminAce = 'purefx.admin' }
  e.load('shared/bridge.lua')
  e.load('bridge/framework/common.lua')
  e.load('bridge/framework/esx.lua')
  return e.Bridge.build('framework', 'esx', 'server'), e, log
end

H.test('ESX server has the whole contract', function()
  local b, e = server({})
  H.ok(e.Bridge.checkPart('framework', b, 'server'))
end)

H.test('ESX: characters online at start are known', function()
  local b = server({ [1] = data(1, 'char1:a') })
  H.eq(b.getCharId(1), 'char1:a')
  H.eq(b.getCharId(2), nil)
  H.eq(b.players(), { 1 })
end)

H.test('ESX: load, logout and drop unload once each', function()
  local b, e = server({})
  local got = {}
  b.onLoaded(function(src, id) got[#got + 1] = 'in ' .. src .. id end)
  b.onUnloaded(function(src, id) got[#got + 1] = 'out ' .. src .. id end)
  e.fire('esx:playerLoaded', '', 1, { source = 1, identifier = 'A' }, false)
  H.ok(b.isCurrent(1, 'A'))
  e.fire('esx:playerDropped', '', 1, 'esx_player_logout')
  e.fire('esx:playerLoaded', '', 1, { source = 1, identifier = 'B' }, true)
  e.fire('playerDropped', 1)
  e.fire('esx:playerDropped', '', 1, 'left')
  H.eq(got, { 'in 1A', 'out 1A', 'in 1B', 'out 1B' })
end)

H.test('ESX: cash is the account money; charge, not enough, refund', function()
  local people = { [1] = data(1, 'A') }
  local b, _, log = server(people)
  local r = b.charge(1, 'cash', 60, 'clothes')
  H.ok(r)
  H.eq(log[1], { 'remove', 'A', 'money', 60, 'clothes' })
  H.no(b.charge(1, 'cash', 60, 'clothes'))
  H.ok(b.refund(r))
  H.eq(people[1].accounts.money, 100)
  H.ok(b.refund(r, 5))
  H.eq(b.getMoney(1, 'cash'), 105)
  H.eq(b.getMoney(1, 'bank'), 50)
  H.eq(b.getMoney(2, 'bank'), 0)
end)

H.test('ESX: nothing to pay never reaches the account functions, which would raise an error', function()
  local b, _, log = server({ [1] = data(1, 'A') })
  local r = b.charge(1, 'cash', 0, 'clothes')
  H.ok(r)
  H.ok(b.refund(r))
  H.eq(log, {})
  H.no(b.charge(2, 'cash', 0, 'x'))
  H.no(b.charge(1, 'cash', -5, 'x'))
end)

local function paying(cash, bank, move)
  local d = data(1, 'A', { accounts = { money = cash, bank = bank } })
  local b, e = server({ [1] = d })
  local ESX = e.exports.es_extended:getSharedObject()
  local get = ESX.GetPlayerFromId
  local function player()
    local p = get(1)
    p.removeAccountMoney = function(name, n) return move(d.accounts, name, -n) end
    p.addAccountMoney = function(name, n) return move(d.accounts, name, n) end
    return p
  end
  ESX.GetPlayerFromId, ESX.GetPlayerFromIdentifier = player, player
  return b, d.accounts
end

local function withOx(a, name, n)
  if name == 'money' and a[name] + n < 0 then return false end
  a[name] = a[name] + n
  return true
end

local function older(a, name, n) a[name] = a[name] + n end

H.test('ESX with ox_inventory takes bank money without looking at the balance; we look first', function()
  local b, a = paying(10, 5, withOx)
  H.no(b.charge(1, 'bank', 140, 'clothes'))
  H.no(b.charge(1, 'cash', 140, 'clothes'))
  H.eq(a, { money = 10, bank = 5 })
  local r = b.charge(1, 'bank', 5, 'clothes')
  H.ok(r)
  H.ok(b.refund(r))
  H.eq(a, { money = 10, bank = 5 })
end)

H.test('ESX before 1.16 answers nothing: the balance says whether the money moved', function()
  local b, a = paying(1000, 0, older)
  local r = b.charge(1, 'cash', 140, 'clothes')
  H.ok(r)
  H.eq(a.money, 860)
  H.ok(b.refund(r, 40))
  H.eq(a.money, 900)
  H.no(b.charge(1, 'bank', 1, 'clothes'))
  local none = paying(1000, 0, function() end)
  H.no(none.charge(1, 'cash', 140, 'clothes'))
end)

H.test('ESX: a refund follows the character to another server id', function()
  local people = { [1] = data(1, 'A') }
  local b = server(people)
  local r = b.charge(1, 'cash', 10, 'x')
  people[1], people[4] = data(1, 'B'), data(4, 'A', { accounts = { money = 90, bank = 0 } })
  H.ok(b.refund(r))
  H.eq({ people[1].accounts.money, people[4].accounts.money }, { 100, 100 })
end)

H.test('ESX: a refund to a character who left goes into the saved accounts', function()
  local people = { [1] = data(1, 'A') }
  local b, _, log = server(people, 1)
  local r = b.charge(1, 'bank', 10, 'x')
  people[1] = nil
  H.ok(b.refund(r))
  H.eq({ log[#log][1], log[#log][3] }, { 'update', { '$.bank', '$.bank', 10, 'A' } })
  local none = server({}, 0)
  H.no(none.refund(r))
end)

H.test('ESX: job, grade, duty and admin; an older ESX without duty counts as on duty', function()
  local b = server({ [1] = data(1, 'A'), [2] = data(2, 'B', { job = { name = 'police', grade = 0, onDuty = false } }), [3] = data(3, 'C', { job = { name = 'police', grade = 1 } }) })
  H.eq(b.getJob(1), { name = 'police', grade = 2, onDuty = true, boss = false })
  H.ok(b.hasJob(1, 'police', 2, true))
  H.no(b.hasJob(1, 'police', 3, false))
  H.no(b.hasJob(2, 'police', 0, true))
  H.ok(b.hasJob(3, 'police', 1, true))
  H.no(b.hasJob(4, 'police', 0, false))
  H.ok(b.isAdmin(9))
  H.no(b.isAdmin(1))
end)

H.test('ESX: the character name', function()
  local b = server({ [1] = data(1, 'A') })
  H.eq({ b.getName(1), b.getName(3) }, { 'Dee Novak', '' })
end)

H.test('ESX: where ox_inventory keeps the items of players and vehicles', function()
  local b = server({})
  H.eq(b.inventoryTables(), {
    { table = 'users', column = 'inventory', keys = { 'identifier' }, meta = 'metadata' },
    { table = 'owned_vehicles', column = 'trunk', keys = { 'plate' }, meta = 'metadata' },
    { table = 'owned_vehicles', column = 'glovebox', keys = { 'plate' }, meta = 'metadata' },
  })
end)

H.test('ESX client: contract, load, job and busy', function()
  local d, cuffed, loaded = { job = { name = 'police', grade = 2, onDuty = true } }, false, true
  local ESX = { GetPlayerData = function() return d end, IsPlayerLoaded = function() return loaded end }
  local e = H.new({ side = 'client', exports = { es_extended = { getSharedObject = function() return ESX end } },
    globals = { PlayerPedId = function() return 1 end, IsPedCuffed = function() return cuffed end } })
  e.load('shared/bridge.lua')
  e.load('bridge/framework/common.lua')
  e.load('bridge/framework/esx.lua')
  local b = e.Bridge.build('framework', 'esx', 'client')
  H.ok(e.Bridge.checkPart('framework', b, 'client'))
  local got = {}
  b.onLoaded(function() got[#got + 1] = 'in' end)
  b.onUnloaded(function() got[#got + 1] = 'out' end)
  b.onJob(function(j) got[#got + 1] = j.name .. tostring(j.onDuty) end)
  e.fire('esx:playerLoaded', 65535, {}, false, {})
  e.fire('esx:setJob', 65535, { name = 'ems', grade = 1, onDuty = false })
  e.fire('esx:onPlayerLogout', 65535)
  H.eq(got, { 'in', 'emsfalse', 'out' })
  H.ok(b.isLoaded())
  loaded = nil
  H.no(b.isLoaded())
  H.eq(b.getJob(), { name = 'police', grade = 2, onDuty = true, boss = false })
  H.no(b.isBusy())
  d.dead = true
  H.ok(b.isBusy())
  d.dead, cuffed = false, true
  H.ok(b.isBusy())
end)

H.test('ESX: a ped without health is down', function()
  local b, e = server({ [1] = data(1, 'A') })
  local health = 200
  e.GetPlayerPed = function(s) return s end
  e.GetEntityHealth = function() return health end
  H.no(b.isDown(1))
  health = 0
  H.ok(b.isDown(1))
end)
