local H = require('harness')

local function data(src, cid, over)
  local d = { source = src, citizenid = cid, money = { cash = 100, bank = 50 }, job = { name = 'police', grade = { level = 2 }, onduty = true }, metadata = {} }
  for k, v in pairs(over or {}) do d[k] = v end
  return d
end

local function server(people, offline)
  local log = {}
  local function player(d, off)
    return d and { PlayerData = d, Functions = {
      RemoveMoney = function(kind, n, why)
        log[#log + 1] = { 'remove', d.citizenid, kind, n, why }
        if n < 0 then return nil end
        if d.money[kind] < n then return false end
        d.money[kind] = d.money[kind] - n
        return true
      end,
      AddMoney = function(kind, n, why)
        log[#log + 1] = { 'add', d.citizenid, kind, n, why }
        if n < 0 then return nil end
        d.money[kind] = d.money[kind] + n
        return true
      end,
      Save = function() log[#log + 1] = { 'save', d.citizenid, off == true } end,
    } } or nil
  end
  local e = H.new({
    exports = { ['qb-core'] = {
      GetPlayers = function()
        local out = {}
        for src in pairs(people) do out[#out + 1] = src end
        return out
      end,
      GetPlayer = function(src) return player(people[src]) end,
      GetPlayerByCitizenId = function(cid)
        for _, d in pairs(people) do if d.citizenid == cid then return player(d) end end
      end,
      GetOfflinePlayerByCitizenId = function(cid) return player(offline and offline[cid], true) end,
    } },
    globals = { IsPlayerAceAllowed = function(src, ace) return src == 9 and ace == 'purefx.admin' end,
      MySQL = { query = { await = function(q) log[#log + 1] = { 'sql', q } return {} end } } },
  })
  e.Config = { AdminAce = 'purefx.admin' }
  e.load('shared/bridge.lua')
  e.load('bridge/framework/common.lua')
  e.load('bridge/framework/qb.lua')
  e.load('bridge/framework/qbcore.lua')
  return e.Bridge.build('framework', 'qbcore', 'server'), e, log
end

H.test('QBCore server has the whole contract', function()
  local b, e = server({})
  H.ok(e.Bridge.checkPart('framework', b, 'server'))
end)

H.test('QBCore: characters online at start are known', function()
  local b = server({ [1] = data(1, 'AAA') })
  H.eq(b.getCharId(1), 'AAA')
  H.eq(b.getCharId(2), nil)
  H.eq(b.players(), { 1 })
end)

H.test('QBCore: load, logout and drop carry the character once', function()
  local b, e = server({})
  local got = {}
  b.onLoaded(function(src, id) got[#got + 1] = 'in ' .. src .. id end)
  b.onUnloaded(function(src, id) got[#got + 1] = 'out ' .. src .. id end)
  e.fire('QBCore:Server:PlayerLoaded', '', { PlayerData = data(1, 'AAA') })
  H.ok(b.isCurrent(1, 'AAA'))
  e.fire('QBCore:Server:OnPlayerUnload', '', 1)
  e.fire('playerDropped', 1)
  e.fire('QBCore:Server:PlayerLoaded', '', { PlayerData = data(1, 'BBB') })
  e.fire('playerDropped', 1)
  H.eq(got, { 'in 1AAA', 'out 1AAA', 'in 1BBB', 'out 1BBB' })
end)

H.test('QBCore: charge, not enough, refund', function()
  local people = { [1] = data(1, 'AAA') }
  local b, _, log = server(people)
  local r = b.charge(1, 'cash', 60, 'clothes')
  H.ok(r)
  H.eq(people[1].money.cash, 40)
  H.eq(log[1], { 'remove', 'AAA', 'cash', 60, 'clothes' })
  H.no(b.charge(1, 'cash', 60, 'clothes'))
  H.ok(b.refund(r))
  H.eq(people[1].money.cash, 100)
  H.ok(b.refund(r, 5))
  H.eq(people[1].money.cash, 105)
  H.eq(b.getMoney(1, 'bank'), 50)
  H.eq(b.getMoney(2, 'bank'), 0)
end)

H.test('QBCore: no answer from RemoveMoney is a refusal', function()
  local b = server({ [1] = data(1, 'AAA') })
  H.eq(b.charge(1, 'cash', -1, 'x'), false)
  H.eq(b.charge(2, 'cash', 1, 'x'), false)
end)

H.test('QBCore: a refund follows the character to another server id', function()
  local people = { [1] = data(1, 'AAA') }
  local b, e = server(people)
  local r = b.charge(1, 'cash', 10, 'x')
  people[1], people[4] = data(1, 'BBB'), data(4, 'AAA')
  e.fire('QBCore:Server:PlayerLoaded', '', { PlayerData = people[1] })
  H.ok(b.refund(r))
  H.eq({ people[1].money.cash, people[4].money.cash }, { 100, 110 })
end)

H.test('QBCore: a refund never writes the saved row of a character who left', function()
  local people, off = { [1] = data(1, 'AAA') }, { AAA = data(nil, 'AAA') }
  local b, e, log = server(people, off)
  local r = b.charge(1, 'bank', 10, 'x')
  people[1] = nil
  e.fire('playerDropped', 1)
  local n = #log
  H.no(b.refund(r))
  H.eq({ off.AAA.money.bank, #log }, { 50, n })
end)

H.test('QBCore: job, grade, duty and admin', function()
  local b = server({ [1] = data(1, 'AAA'), [2] = data(2, 'BBB', { job = { name = 'police', grade = { level = 0 }, onduty = false } }) })
  H.eq(b.getJob(1), { name = 'police', grade = 2, onDuty = true, boss = false })
  H.ok(b.hasJob(1, 'police', 2, true))
  H.no(b.hasJob(1, 'police', 3, false))
  H.no(b.hasJob(2, 'police', 0, true))
  H.no(b.hasJob(3, 'police', 0, false))
  H.ok(b.isAdmin(9))
  H.no(b.isAdmin(1))
end)

H.test('QBCore: the character name', function()
  local b = server({ [1] = data(1, 'AAA', { charinfo = { firstname = 'Dee', lastname = 'Novak' } }) })
  H.eq({ b.getName(1), b.getName(3) }, { 'Dee Novak', '' })
end)

H.test('QBCore: where ox_inventory keeps the items of players and vehicles', function()
  local b = server({})
  H.eq(b.inventoryTables(), {
    { table = 'players', column = 'inventory', keys = { 'citizenid' }, meta = 'metadata' },
    { table = 'player_vehicles', column = 'trunk', keys = { 'id' }, meta = 'metadata' },
    { table = 'player_vehicles', column = 'glovebox', keys = { 'id' }, meta = 'metadata' },
  })
end)

H.test('QBCore client: contract, load, job and busy', function()
  local d = data(1, 'AAA')
  local e = H.new({ side = 'client', exports = { ['qb-core'] = { GetPlayerData = function() return d end } } })
  e.LocalPlayer = { state = { isLoggedIn = true } }
  e.load('shared/bridge.lua')
  e.load('bridge/framework/common.lua')
  e.load('bridge/framework/qb.lua')
  e.load('bridge/framework/qbcore.lua')
  local b = e.Bridge.build('framework', 'qbcore', 'client')
  H.ok(e.Bridge.checkPart('framework', b, 'client'))
  local got = {}
  b.onLoaded(function() got[#got + 1] = 'in' end)
  b.onUnloaded(function() got[#got + 1] = 'out' end)
  b.onJob(function(j) got[#got + 1] = j.name .. tostring(j.onDuty) end)
  e.fire('QBCore:Client:OnPlayerLoaded', '')
  e.fire('QBCore:Client:OnJobUpdate', '', { name = 'ems', grade = { level = 1 }, onduty = false })
  e.fire('QBCore:Client:OnPlayerUnload', '')
  H.eq(got, { 'in', 'emsfalse', 'out' })
  H.ok(b.isLoaded())
  H.eq(b.getJob(), { name = 'police', grade = 2, onDuty = true, boss = false })
  H.no(b.isBusy())
  for _, k in ipairs({ 'isdead', 'inlaststand', 'ishandcuffed' }) do
    d.metadata = { [k] = true }
    H.ok(b.isBusy(), k)
  end
end)

H.test('QBCore: an account that QBCore lets below zero still pays only what it holds', function()
  local people = { [1] = data(1, 'AAA') }
  local core = H.new({ exports = { ['qb-core'] = {
    GetPlayers = function() return { 1 } end,
    GetPlayer = function(src)
      return people[src] and { PlayerData = people[src], Functions = { RemoveMoney = function(kind, n)
        people[src].money[kind] = people[src].money[kind] - n
        return true
      end } }
    end,
  } }, globals = { IsPlayerAceAllowed = function() end } })
  core.Config = { AdminAce = 'purefx.admin' }
  for _, f in ipairs({ 'shared/bridge', 'bridge/framework/common', 'bridge/framework/qb', 'bridge/framework/qbcore' }) do core.load(f .. '.lua') end
  local b = core.Bridge.build('framework', 'qbcore', 'server')
  H.no(b.charge(1, 'bank', 51, 'x'))
  H.eq(people[1].money.bank, 50)
  H.ok(b.charge(1, 'bank', 50, 'x'))
  H.eq(people[1].money.bank, 0)
end)

H.test('QBCore: down, in last stand or cuffed', function()
  local people = { [1] = data(1, 'AAA') }
  local b = server(people)
  H.no(b.isDown(1))
  H.no(b.isDown(2))
  for _, k in ipairs({ 'isdead', 'inlaststand', 'ishandcuffed' }) do
    people[1].metadata = { [k] = true }
    H.ok(b.isDown(1), k)
  end
end)
