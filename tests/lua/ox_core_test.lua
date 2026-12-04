local H = require('harness')

local GROUPS = {
  ['group.police'] = { name = 'police', type = 'job', grades = { 'Cadet', 'Officer', 'Chief' }, accountRoles = { ['3'] = 'owner' } },
  ['group.ballas'] = { name = 'ballas', type = 'gang', grades = { 'Member' }, accountRoles = {} },
}

local function oxServer(people, opts)
  opts = opts or {}
  local items, accounts, log = { [1] = { money = 100 } }, { [11] = { id = 501, balance = 50 } }, {}
  local function account(id) for cid, a in pairs(accounts) do if a.id == id then return a, cid end end end
  local core = {
    GetPlayer = function(src) return people[src] end,
    GetPlayers = function() local out = {} for _, p in pairs(people) do out[#out + 1] = p end return out end,
    CallPlayer = function(src, method, arg)
      local p = people[src]
      if not p then return nil end
      if method == 'get' then return p.meta[arg] end
      if method == 'getGroup' then if p.groups[arg] then return p.groups[arg] end return end
      if method == 'getGroupByType' then
        for name, grade in pairs(p.groups) do
          if GROUPS['group.' .. name].type == arg then return { name, grade } end
        end
      end
    end,
    GetCharacterAccount = function(cid)
      log[#log + 1] = { 'account', cid, math.type(cid) }
      local a = accounts[cid]
      return a and { accountId = a.id } or nil
    end,
    CallAccount = function(id, method, arg)
      local a = account(id)
      if method == 'get' then return a[arg] end
      log[#log + 1] = { method, id, arg.amount, arg.message }
      if method == 'removeBalance' then
        if a.balance < arg.amount then return { success = false, message = 'insufficient_balance' } end
        a.balance = a.balance - arg.amount
        return { success = true }
      end
      if method == 'addBalance' then
        a.balance = a.balance + arg.amount
        return { success = true }
      end
    end,
  }
  local inv = {
    GetItemCount = function(src, name) return items[src] and items[src][name] or 0 end,
    RemoveItem = function(src, name, n)
      log[#log + 1] = { 'take', src, name, n }
      if (items[src] and items[src][name] or 0) < n then return false end
      items[src][name] = items[src][name] - n
      return true
    end,
    AddItem = function(src, name, n)
      log[#log + 1] = { 'give', src, name, n }
      items[src] = items[src] or {}
      items[src][name] = (items[src][name] or 0) + n
      return true
    end,
  }
  local state = { [1] = { isDead = false } }
  local e = H.new({
    exports = { ox_core = core, ox_inventory = inv },
    globals = {
      IsPlayerAceAllowed = function(src, ace) return src == 9 and ace == 'purefx.admin' end,
      Player = function(src) return { state = state[src] or {} } end,
      MySQL = { query = { await = function(q) log[#log + 1] = { 'sql', q } return {} end } },
    },
  })
  for k, v in pairs(GROUPS) do e.GlobalState[k] = v end
  e.Config = { AdminAce = 'purefx.admin' }
  e.load('shared/bridge.lua')
  e.load('bridge/framework/common.lua')
  e.load('bridge/framework/ox_core.lua')
  return e.Bridge.build('framework', 'ox_core', 'server'), e, { items = items, accounts = accounts, log = log, state = state }
end

local function person(src, cid, groups, meta)
  return { source = src, charId = cid, userId = src * 10, groups = groups or {}, meta = meta or {} }
end

H.test('ox_core server has the whole contract', function()
  local b, e = oxServer({})
  H.ok(e.Bridge.checkPart('framework', b, 'server'))
end)

H.test('ox_core: characters online at start are known; players still choosing are not', function()
  local b = oxServer({ [1] = person(1, 11), [2] = { source = 2, userId = 20 } })
  H.eq({ b.getCharId(1), b.getCharId(2), b.players() }, { '11', nil, { 1 } })
end)

H.test('ox_core: load and logout events carry the character once', function()
  local b, e = oxServer({})
  local got = {}
  b.onLoaded(function(src, id) got[#got + 1] = 'in ' .. src .. ':' .. id end)
  b.onUnloaded(function(src, id) got[#got + 1] = 'out ' .. src .. ':' .. id end)
  e.fire('ox:playerLoaded', '', 1, 10, 11)
  H.ok(b.isCurrent(1, '11'))
  e.fire('ox:playerLogout', '', 1, 10, 11)
  e.fire('playerDropped', 1)
  e.fire('ox:playerLoaded', '', 1, 10, 12)
  e.fire('playerDropped', 1)
  H.eq(got, { 'in 1:11', 'out 1:11', 'in 1:12', 'out 1:12' })
end)

H.test('ox_core: cash is the money item, bank is the character account', function()
  local b, _, s = oxServer({ [1] = person(1, 11) })
  H.eq({ b.getMoney(1, 'cash'), b.getMoney(1, 'bank'), b.getMoney(2, 'bank'), b.getMoney(1, 'crypto') }, { 100, 50, 0, 0 })
  local r = b.charge(1, 'cash', 60, 'clothes')
  H.ok(r)
  H.eq(s.items[1].money, 40)
  H.no(b.charge(1, 'cash', 60, 'clothes'))
  H.ok(b.refund(r))
  H.eq(s.items[1].money, 100)
  local r2 = b.charge(1, 'bank', 30, 'clothes')
  H.ok(r2)
  H.eq(s.accounts[11].balance, 20)
  H.no(b.charge(1, 'bank', 30, 'clothes'))
  H.ok(b.refund(r2, 5))
  H.eq(s.accounts[11].balance, 25)
  for _, l in ipairs(s.log) do
    if l[1] == 'account' then H.eq(l[3], 'integer', 'charId sent as a number, never a stateId string') end
  end
end)

H.test('ox_core: a free charge touches nothing', function()
  local b, _, s = oxServer({ [1] = person(1, 11) })
  local r = b.charge(1, 'bank', 0, 'free')
  H.ok(r)
  H.ok(b.refund(r))
  for _, l in ipairs(s.log) do H.no(l[1] == 'removeBalance' or l[1] == 'addBalance' or l[1] == 'take' or l[1] == 'give', l[1]) end
end)

H.test('ox_core: cash goes back only to the same character; bank goes back after they left', function()
  local people = { [1] = person(1, 11) }
  local b, e, s = oxServer(people)
  e.fire('ox:playerLoaded', '', 1, 10, 11)
  local cash, bank = b.charge(1, 'cash', 10, 'x'), b.charge(1, 'bank', 10, 'x')
  e.fire('ox:playerLogout', '', 1, 10, 11)
  e.fire('ox:playerLoaded', '', 1, 10, 12)
  H.no(b.refund(cash))
  H.eq(s.items[1].money, 90)
  H.ok(b.refund(bank))
  H.eq(s.accounts[11].balance, 50)
end)

H.test('ox_core: the job is the job-type group; duty is the active group; the owner role is the boss', function()
  local b = oxServer({
    [1] = person(1, 11, { police = 3, ballas = 1 }, { activeGroup = 'police', name = 'Dee Novak' }),
    [2] = person(2, 12, { police = 1 }),
    [3] = person(3, 13, { ballas = 1 }),
  })
  H.eq(b.getJob(1), { name = 'police', grade = 3, onDuty = true, boss = true })
  H.eq(b.getJob(2), { name = 'police', grade = 1, onDuty = false, boss = false })
  H.eq({ b.getJob(3), b.getJob(4) }, { nil, nil })
  H.ok(b.hasJob(1, 'police', 3, true))
  H.no(b.hasJob(2, 'police', 0, true))
  H.ok(b.hasJob(2, 'police', 0, false))
  H.no(b.hasJob(2, 'police', 2, false))
  H.ok(b.hasJob(3, 'ballas', 0, false))
  H.no(b.hasJob(4, 'police', 0, false))
  H.eq({ b.getName(1), b.getName(2), b.getName(4) }, { 'Dee Novak', '', '' })
  H.ok(b.isAdmin(9))
end)

H.test('ox_core: down when ox_core marks the player dead', function()
  local b, _, s = oxServer({ [1] = person(1, 11) })
  H.no(b.isDown(1))
  s.state[1].isDead = true
  H.ok(b.isDown(1))
  H.no(b.isDown(2))
end)

H.test('ox_core: where ox_inventory keeps the items of characters and vehicles', function()
  local b = oxServer({})
  H.eq(b.inventoryTables(), {
    { table = 'character_inventory', column = 'inventory', keys = { 'charid' }, meta = 'metadata' },
    { table = 'vehicles', column = 'trunk', keys = { 'id' }, meta = 'metadata' },
    { table = 'vehicles', column = 'glovebox', keys = { 'id' }, meta = 'metadata' },
  })
end)

local function oxClient(me)
  local core = {
    GetPlayer = function() return { charId = me.charId } end,
    CallPlayer = function(method, arg)
      if method == 'get' then return me.meta[arg] end
      if method == 'getGroupByType' then
        for name, grade in pairs(me.groups) do
          if GROUPS['group.' .. name].type == arg then return { name, grade } end
        end
      end
    end,
  }
  local e = H.new({ side = 'client', exports = { ox_core = core }, globals = { IsPedCuffed = function() return me.cuffed == true end, PlayerPedId = function() return 1 end } })
  for k, v in pairs(GROUPS) do e.GlobalState[k] = v end
  e.LocalPlayer = { state = { isDead = false } }
  e.load('shared/bridge.lua')
  e.load('bridge/framework/common.lua')
  e.load('bridge/framework/ox_core.lua')
  return e.Bridge.build('framework', 'ox_core', 'client'), e
end

H.test('ox_core client: contract, load, logout, job changes and busy', function()
  local me = { charId = nil, groups = {}, meta = {} }
  local b, e = oxClient(me)
  H.ok(e.Bridge.checkPart('framework', b, 'client'))
  H.no(b.isLoaded())
  local got = {}
  b.onLoaded(function() got[#got + 1] = 'in' end)
  b.onUnloaded(function() got[#got + 1] = 'out' end)
  b.onJob(function(j) got[#got + 1] = j and (j.name .. j.grade .. tostring(j.onDuty)) or 'none' end)
  me.charId = 11
  e.fire('ox:playerLoaded', '')
  H.ok(b.isLoaded())
  me.groups.police = 2
  e.fire('ox:setGroup', '', 'police', 2)
  e.advance(10)
  me.meta.activeGroup = 'police'
  e.invoker = 'some_other_resource'
  e.fire('ox:player:activeGroup', '', 'police')
  e.invoker = 'ox_core'
  e.fire('ox:player:activeGroup', '', 'police')
  e.fire('ox:playerLogout', '')
  H.no(b.isLoaded())
  H.eq(got, { 'in', 'police2false', 'police2true', 'out' })
  H.eq(b.getJob(), { name = 'police', grade = 2, onDuty = true, boss = false })
  H.no(b.isBusy())
  e.LocalPlayer.state.isDead = true
  H.ok(b.isBusy())
  e.LocalPlayer.state.isDead = false
  me.cuffed = true
  H.ok(b.isBusy())
end)

H.test('ox_core client: a character already loaded when the resource starts counts as loaded', function()
  local b = oxClient({ charId = 11, groups = {}, meta = {} })
  H.ok(b.isLoaded())
end)
