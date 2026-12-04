local H = require('harness')

local function player(src, cid, over)
  local d = { source = src, citizenid = cid, job = { name = 'police', grade = { level = 2 }, onduty = true }, metadata = {} }
  for k, v in pairs(over or {}) do d[k] = v end
  return { PlayerData = d }
end

local function server(players)
  local money, log = { [1] = { cash = 100, bank = 50 } }, {}
  local e = H.new({
    exports = { qbx_core = {
      GetPlayer = function(src) return players[src] end,
      GetQBPlayers = function() return players end,
      GetMoney = function(src, kind) return money[src] and money[src][kind] or false end,
      RemoveMoney = function(src, kind, n, why)
        log[#log + 1] = { 'remove', src, kind, n, why }
        if not money[src] or money[src][kind] < n then return false end
        money[src][kind] = money[src][kind] - n
        return true
      end,
      AddMoney = function(src, kind, n, why)
        log[#log + 1] = { 'add', src, kind, n, why }
        money[src][kind] = money[src][kind] + n
        return true
      end,
    } },
    globals = { IsPlayerAceAllowed = function(src, ace) return src == 9 and ace == 'purefx.admin' end,
      MySQL = { query = { await = function(q) log[#log + 1] = { 'sql', q } return {} end } } },
  })
  e.Config = { AdminAce = 'purefx.admin' }
  e.load('shared/bridge.lua')
  e.load('bridge/framework/common.lua')
  e.load('bridge/framework/qb.lua')
  e.load('bridge/framework/qbox.lua')
  return e.Bridge.build('framework', 'qbox', 'server'), e, money, log
end

H.test('Qbox server has the whole contract', function()
  local b, e = server({})
  H.ok(e.Bridge.checkPart('framework', b, 'server'))
end)

H.test('Qbox: characters online at start are known', function()
  local b = server({ [1] = player(1, 'AAA') })
  H.eq(b.getCharId(1), 'AAA')
  H.eq(b.getCharId(2), nil)
  H.eq(b.players(), { 1 })
end)

H.test('Qbox: load and logout events carry the character once', function()
  local b, e = server({})
  local got = {}
  b.onLoaded(function(src, id) got[#got + 1] = 'in ' .. src .. id end)
  b.onUnloaded(function(src, id) got[#got + 1] = 'out ' .. src .. id end)
  e.fire('QBCore:Server:PlayerLoaded', '', player(1, 'AAA'))
  H.ok(b.isCurrent(1, 'AAA'))
  e.fire('qbx_core:server:playerLoggedOut', '', 1)
  e.fire('playerDropped', 1)
  e.fire('QBCore:Server:PlayerLoaded', '', player(1, 'BBB'))
  e.fire('playerDropped', 1)
  H.eq(got, { 'in 1AAA', 'out 1AAA', 'in 1BBB', 'out 1BBB' })
  H.no(b.isCurrent(1, 'AAA'))
end)

H.test('Qbox: a switch without a logout unloads the old character first', function()
  local b, e = server({})
  local got = {}
  b.onLoaded(function(_, id) got[#got + 1] = 'in ' .. id end)
  b.onUnloaded(function(_, id) got[#got + 1] = 'out ' .. id end)
  e.fire('QBCore:Server:PlayerLoaded', '', player(1, 'AAA'))
  e.fire('QBCore:Server:PlayerLoaded', '', player(1, 'BBB'))
  H.eq(got, { 'in AAA', 'out AAA', 'in BBB' })
end)

H.test('Qbox: charge, not enough, refund', function()
  local b, _, money, log = server({ [1] = player(1, 'AAA') })
  local r = b.charge(1, 'cash', 60, 'clothes')
  H.ok(r)
  H.eq(money[1].cash, 40)
  H.eq(log[1], { 'remove', 1, 'cash', 60, 'clothes' })
  H.no(b.charge(1, 'cash', 60, 'clothes'))
  H.ok(b.refund(r))
  H.eq(money[1].cash, 100)
  H.ok(b.refund(r, 5))
  H.eq(money[1].cash, 105)
  H.eq(b.getMoney(1, 'bank'), 50)
  H.eq(b.getMoney(2, 'bank'), 0)
end)

H.test('Qbox: job, grade, duty and admin', function()
  local b = server({ [1] = player(1, 'AAA'), [2] = player(2, 'BBB', { job = { name = 'police', grade = { level = 0 }, onduty = false } }) })
  H.eq(b.getJob(1), { name = 'police', grade = 2, onDuty = true, boss = false })
  H.ok(b.hasJob(1, 'police', 2, true))
  H.no(b.hasJob(1, 'police', 3, false))
  H.no(b.hasJob(2, 'police', 0, true))
  H.ok(b.hasJob(2, 'police', 0, false))
  H.no(b.hasJob(3, 'police', 0, false))
  H.ok(b.isAdmin(9))
  H.no(b.isAdmin(1))
end)

H.test('Qbox: the character name', function()
  local b = server({ [1] = player(1, 'AAA', { charinfo = { firstname = 'Dee', lastname = 'Novak' } }), [2] = player(2, 'BBB') })
  H.eq({ b.getName(1), b.getName(2), b.getName(3) }, { 'Dee Novak', '', '' })
end)

H.test('Qbox: a table is made, and a database error is a reason', function()
  local b, e, _, log = server({})
  H.ok(b.ensureTable('t', 'CREATE'))
  H.eq(log[1], { 'sql', 'CREATE' })
  e.MySQL.query.await = function() error('no database', 0) end
  local ok, why = b.ensureTable('t', 'CREATE')
  H.no(ok)
  H.ok(why:find('no database'))
end)

H.test('Qbox: where ox_inventory keeps the items of players and vehicles', function()
  local b = server({})
  H.eq(b.inventoryTables(), {
    { table = 'players', column = 'inventory', keys = { 'citizenid' }, meta = 'metadata' },
    { table = 'player_vehicles', column = 'trunk', keys = { 'id' }, meta = 'metadata' },
    { table = 'player_vehicles', column = 'glovebox', keys = { 'id' }, meta = 'metadata' },
  })
end)

H.test('Qbox: a refund never goes to another character or to one who left', function()
  local b, e, _, log = server({ [1] = player(1, 'AAA') })
  local r = b.charge(1, 'cash', 10, 'x')
  e.fire('QBCore:Server:PlayerLoaded', '', player(1, 'BBB'))
  local n = #log
  H.no(b.refund(r))
  H.eq(#log, n)
end)

local function client(data)
  local e = H.new({ side = 'client', exports = { qbx_core = { GetPlayerData = function() return data end } } })
  e.LocalPlayer = { state = { isLoggedIn = true } }
  e.load('shared/bridge.lua')
  e.load('bridge/framework/common.lua')
  e.load('bridge/framework/qb.lua')
  e.load('bridge/framework/qbox.lua')
  return e.Bridge.build('framework', 'qbox', 'client'), e
end

H.test('Qbox client: contract, load, job and busy', function()
  local data = player(1, 'AAA').PlayerData
  local b, e = client(data)
  H.ok(e.Bridge.checkPart('framework', b, 'client'))
  local got = {}
  b.onLoaded(function() got[#got + 1] = 'in' end)
  b.onUnloaded(function() got[#got + 1] = 'out' end)
  b.onJob(function(j) got[#got + 1] = j.name .. tostring(j.onDuty) end)
  e.fire('QBCore:Client:OnPlayerLoaded', '')
  e.fire('QBCore:Client:OnJobUpdate', '', { name = 'ems', grade = { level = 1 }, onduty = false })
  e.fire('QBCore:Client:OnPlayerUnload', '')
  H.eq(got, { 'in', 'emsfalse', 'out' })
  H.eq(b.getJob(), { name = 'police', grade = 2, onDuty = true, boss = false })
  H.no(b.isBusy())
  for _, k in ipairs({ 'isdead', 'inlaststand', 'ishandcuffed' }) do
    data.metadata = { [k] = true }
    H.ok(b.isBusy(), k)
  end
end)

H.test('Qbox: an account that Qbox lets below zero still pays only what it holds', function()
  local bank = 100
  local e = H.new({ exports = { qbx_core = {
    GetPlayer = function() end, GetQBPlayers = function() return { [1] = player(1, 'AAA') } end,
    GetMoney = function() return bank end,
    RemoveMoney = function(_, _, n) bank = bank - n return true end,
  } }, globals = { IsPlayerAceAllowed = function() end } })
  e.Config = { AdminAce = 'purefx.admin' }
  for _, f in ipairs({ 'shared/bridge', 'bridge/framework/common', 'bridge/framework/qb', 'bridge/framework/qbox' }) do e.load(f .. '.lua') end
  local b = e.Bridge.build('framework', 'qbox', 'server')
  H.no(b.charge(1, 'bank', 101, 'x'))
  H.eq(bank, 100)
  H.ok(b.charge(1, 'bank', 100, 'x'))
  H.eq(bank, 0)
end)

H.test('Qbox: the character ends when the logout starts, before Qbox waits', function()
  local b, e = server({ [1] = player(1, 'AAA') })
  local out = 0
  b.onUnloaded(function() out = out + 1 end)
  e.fire('QBCore:Server:OnPlayerUnload', '', 1)
  H.no(b.isCurrent(1, 'AAA'))
  e.fire('qbx_core:server:playerLoggedOut', '', 1)
  H.eq(out, 1)
end)

H.test('Qbox: down, in last stand or cuffed', function()
  local people = { [1] = player(1, 'AAA') }
  local b = server(people)
  H.no(b.isDown(1))
  H.no(b.isDown(2))
  for _, k in ipairs({ 'isdead', 'inlaststand', 'ishandcuffed' }) do
    people[1].PlayerData.metadata = { [k] = true }
    H.ok(b.isDown(1), k)
  end
end)
