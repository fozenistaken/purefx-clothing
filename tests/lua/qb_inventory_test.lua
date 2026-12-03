local H = require('harness')

local function setup(item)
  local S = { items = {}, slots = 5, max = 1000, log = {}, loaded = true, stash = {}, set = {} }
  local def = { name = 'clothing', weight = 100, unique = true, useable = true }
  if item == false then def = nil elseif item then def = item end
  local function used()
    local n = 0
    for _ in pairs(S.items) do n = n + 1 end
    return n
  end
  local inv = {
    AddItem = function(src, name, amount, slot, info, reason)
      S.log[#S.log + 1] = { 'add', src, name, amount, slot or 'none', reason }
      if (used() + 1) * def.weight > S.max then return false end
      local at = slot or nil
      if not at then
        for i = 1, S.slots do if not S.items[i] then at = i break end end
      end
      if not at then return false end
      S.items[at] = { name = name, amount = amount, info = info, slot = at, unique = def.unique }
      return true
    end,
    RemoveItem = function(_, name, amount, slot)
      local x = S.items[slot]
      if not x or x.name ~= name or x.amount < amount then return false end
      S.items[slot] = nil
      return true
    end,
    GetItemBySlot = function(_, slot) return S.loaded and S.items[slot] or nil end,
    GetItemsByName = function(_, name)
      if not S.loaded then return nil end
      local out = {}
      for _, x in pairs(S.items) do if x.name == name then out[#out + 1] = x end end
      return out
    end,
    CanAddItem = function(_, _, amount)
      if (used() + amount) * def.weight > S.max then return false, 'weight' end
      if used() >= S.slots then return false, 'slots' end
      return true
    end,
    GetSlots = function() return used(), S.slots - used() end,
    GetInventory = function(id) return S.stash[id] end,
    SetInventory = function(id, items, reason) S.set[#S.set + 1] = { id, items, reason } end,
  }
  local core = {
    GetShared = function(ns, name) return ns == 'Items' and name == 'clothing' and def or { bread = { name = 'bread' } } end,
    CreateUseableItem = function(name, fn) S.use = { name, fn } end,
  }
  local e = H.new({ exports = { ['qb-inventory'] = inv, ['qb-core'] = core } })
  e.Config = { ItemName = 'clothing' }
  e.DB = {
    run = function(list) S.ran = list return true end,
    rows = function(...) S.asked = { ... } return S.rows or {} end,
  }
  e.load('shared/bridge.lua')
  e.load('bridge/inventory/qb-inventory.lua')
  return e.Bridge.build('inventory', 'qb-inventory', 'server'), S, e
end

local function piece(uid, weight) return { uid = uid, slot = 'top', li = 1, weight = weight } end

H.test('qb-inventory has the whole contract', function()
  local b, _, e = setup()
  H.ok(e.Bridge.checkPart('inventory', b, 'server'))
end)

H.test('qb-inventory: ready names the install step', function()
  H.ok((setup()).ready())
  local ok, why = (setup(false)).ready()
  H.no(ok)
  H.ok(why:find('clothing') and why:find('items.lua'))
  ok, why = (setup({ name = 'clothing', weight = 1, unique = false, useable = true })).ready()
  H.no(ok)
  H.ok(why:find('unique'))
  ok, why = (setup({ name = 'clothing', weight = 1, unique = true, useable = false })).ready()
  H.no(ok)
  H.ok(why:find('useable'))
end)

H.test('qb-inventory: one weight for every piece is said once', function()
  local b, _, e = setup()
  b.ready()
  b.ready()
  local n = 0
  for _, line in ipairs(e.printed) do if line:find('weight') then n = n + 1 end end
  H.eq(n, 1)
end)

H.test('qb-inventory: add never passes a slot, so it can never overwrite', function()
  local b, S = setup()
  S.items[3] = { name = 'bread', slot = 3, amount = 1 }
  H.ok(b.add(1, piece('a'), 3))
  H.eq(S.log[1][5], 'none')
  H.eq(S.items[3].name, 'bread')
  H.eq(S.items[1].info.uid, 'a')
end)

H.test('qb-inventory: list, get, take', function()
  local b, S = setup()
  b.add(1, piece('a'))
  b.add(1, piece('b'))
  H.eq(b.get(1, 2).uid, 'b')
  H.eq(b.get(1, 4), nil)
  H.eq(b.get(1, 'x'), nil)
  local list = b.list(1)
  H.eq({ #list, list[1].slot, list[2].piece.uid }, { 2, 1, 'b' })
  H.eq(b.take(1, 2, 'b').uid, 'b')
  H.eq(S.items[2], nil)
end)

H.test('qb-inventory: take with the wrong uid changes nothing', function()
  local b, S = setup()
  b.add(1, piece('a'))
  b.add(1, piece('b'))
  H.eq(b.take(1, 1, 'b'), nil)
  H.ok(S.items[1] and S.items[2])
end)

H.test('qb-inventory: another item in the slot is no piece', function()
  local b, S = setup()
  S.items[1] = { name = 'bread', slot = 1, amount = 1, info = { uid = 'a' } }
  S.items[2] = { name = 'clothing', slot = 2, amount = 1, info = '' }
  H.eq(b.get(1, 1), nil)
  H.eq(b.get(1, 2), nil)
  H.eq(b.list(1), {})
end)

H.test('qb-inventory: can carry counts weight and free slots for all pieces', function()
  local b, S = setup()
  H.ok(b.canCarry(1, {}))
  S.slots = 2
  H.ok(b.canCarry(1, { piece('a'), piece('b') }))
  H.no(b.canCarry(1, { piece('a'), piece('b'), piece('c') }))
  S.slots, S.max = 10, 250
  H.no(b.canCarry(1, { piece('a'), piece('b'), piece('c') }))
end)

H.test('qb-inventory: an inventory that has not loaded is nil, not empty', function()
  local b, S = setup()
  S.loaded = false
  H.eq(b.list(1), nil)
end)

H.test('qb-inventory: using the item says which slot', function()
  local b, S = setup()
  local got
  b.onUse(function(src, slot) got = { src, slot } end)
  H.eq(S.use[1], 'clothing')
  S.use[2](7, { name = 'clothing', slot = 4 })
  H.eq(got, { 7, 4 })
end)

H.test('qb-inventory: commit runs the queries, and the saved places are known', function()
  local b, S = setup()
  H.ok(b.commit(1, { 'x' }))
  H.eq(S.ran, { 'x' })
  H.eq(b.savedIn(), {
    { table = 'players', column = 'inventory', keys = { 'citizenid' }, meta = 'info' },
    { table = 'inventories', column = 'items', keys = { 'identifier' }, meta = 'info' },
  })
end)

H.test('qb-inventory: after a move, the stashes in memory get the moved pieces', function()
  local b, S, e = setup()
  S.rows = { { identifier = 'stash1', items = '[{"name":"clothing","slot":1,"info":{"li":9}}]' }, { identifier = 'bad', items = '{' } }
  local run = e.spawn(b.moved)
  H.no(run.done)
  S.stash.stash1 = { items = {} }
  e.advance(200)
  H.ok(run.done)
  H.eq(S.asked, { 'inventories', { 'identifier', 'items' }, 'items', '%"clothing"%' })
  H.eq({ #S.set, S.set[1][1], S.set[1][2][1].info.li }, { 1, 'stash1', 9 })
end)

H.test('qb-inventory: a stash that never loads is told in the console', function()
  local b, S, e = setup()
  S.rows = { { identifier = 'stash1', items = '[]' } }
  local run = e.spawn(b.moved)
  e.advance(60000)
  H.ok(run.done)
  H.eq(#S.set, 0)
  H.ok(table.concat(e.printed, '\n'):find('stash1'))
end)

local F = require('fakes')

local function game()
  local S = { [1] = {}, [2] = {} }
  local function free(bag)
    local i = 1
    while bag[i] do i = i + 1 end
    return i
  end
  local inv = {
    AddItem = function(src, name, n, slot, info)
      slot = slot or free(S[src])
      S[src][slot] = { name = name, amount = n, info = info or {}, slot = slot }
      return true
    end,
    RemoveItem = function(src, name, n, slot)
      local x = S[src][slot]
      if not x or x.name ~= name or x.amount < n then return false end
      S[src][slot] = nil
      return true
    end,
    GetItemBySlot = function(src, slot) return S[src][slot] end,
    GetItemsByName = function(src, name)
      local out = {}
      for _, x in pairs(S[src]) do if x.name == name then out[#out + 1] = x end end
      return out
    end,
    CanAddItem = function() return true end,
    GetSlots = function() return 0, 20 end,
  }
  local e = H.new({ files = {}, exports = { ['qb-inventory'] = inv, ['qb-core'] = { CreateUseableItem = function(_, fn) S.use = fn end } },
    globals = { GetPlayerPed = function(s) return s end, GetEntityModel = function() return H.joaat('mp_m_freemode_01') end, GetEntityCoords = function() return H.vec(0, 0, 0) end } })
  e.load('config.lua')
  e.Config.Stores = { { coords = H.vec(0, 0, 0), radius = 3.0 } }
  for _, f in ipairs({ 'shared/bridge', 'shared/locale', 'shared/pieces', 'shared/live', 'server/guard' }) do e.load(f .. '.lua') end
  local t = { e = e, S = S, inv = inv, db = F.db(e), fw = F.framework(e), ui = F.ui(e) }
  local qb = (function()
    e.load('bridge/inventory/qb-inventory.lua')
    return e.Bridge.build('inventory', 'qb-inventory', 'server')
  end)()
  e.Bridge.framework, e.Bridge.inventory, e.Bridge.ui, e.Bridge.names = t.fw.impl, qb, t.ui.impl, { inventory = 'qb-inventory' }
  e.Bridge.onReady = function(fn) fn() end
  for _, f in ipairs({ 'live', 'records', 'worn', 'prices', 'store', 'api' }) do e.load('server/' .. f .. '.lua') end
  t.fw.money[1] = { cash = 1000, bank = 0 }
  for src = 1, 2 do
    for _, fn in ipairs(t.fw.loaded) do e.spawn(fn, src, t.fw.chars[src]) end
  end
  e.advance(2000)
  function t.giveItem(src, target, slot, info)
    local x = S[src][slot]
    assert(inv.RemoveItem(src, x.name, 1, slot))
    return inv.AddItem(target, x.name, 1, false, info)
  end
  function t.drop(src, slot, item)
    assert(inv.RemoveItem(src, item.name, item.amount, slot))
    return item
  end
  function t.pickUp(src, drop) return inv.AddItem(src, drop.name, drop.amount, false, drop.info) end
  function t.worn(char)
    local out = {}
    for uid, r in pairs(t.db.worn) do if r.char == char and r.slot then out[r.slot] = r.piece.li end end
    return out
  end
  function t.buy(li) return t.ui.call('buy', 1, { { cat = 'tops', coll = 'pack_m1', li = li, tex = 0 } }, 'cash', false) end
  return t
end

local FORGED = { g = 'm', slot = 'top', coll = 'police_pack', li = 8, tex = 0, label = 'Police', description = 'x', shirt = 'auto', shirtTex = 0, uid = 'aaaabbbbccccdddd', stamp = '1111222233334444' }

local function forged(over)
  local out = {}
  for k, v in pairs(FORGED) do out[k] = v end
  for k, v in pairs(over or {}) do out[k] = v end
  return out
end

H.test('qb-inventory: a bought piece wears, also after it was given away and after a drop', function()
  local t = game()
  H.ok(t.buy(3))
  H.ok(t.ui.call('wear', 1, 1))
  H.ok(t.ui.call('takeOff', 1, 'top'))
  H.ok(t.giveItem(1, 2, 1, t.S[1][1].info))
  H.ok(t.ui.call('wear', 2, 1))
  H.ok(t.ui.call('takeOff', 2, 'top'))
  local x = t.S[2][1]
  H.ok(t.pickUp(1, t.drop(2, 1, { name = x.name, amount = 1, info = x.info })))
  H.ok(t.ui.call('wear', 1, 1))
  H.eq(t.worn('A'), { top = 3 })
end)

H.test('qb-inventory: a forged item given to oneself or to a friend is refused', function()
  for _, to in ipairs({ 1, 2 }) do
    local t = game()
    H.ok(t.buy(3))
    H.ok(t.giveItem(1, to, 1, forged()))
    H.eq({ t.ui.call('wear', to, 1) }, { false, 'fake' })
    H.eq({ t.worn('A'), t.worn('B') }, { {}, {} })
  end
end)

H.test('qb-inventory: a forged item from a drop is refused', function()
  local t = game()
  H.ok(t.buy(3))
  H.ok(t.pickUp(2, t.drop(1, 1, { name = 'clothing', amount = 1, info = forged() })))
  H.eq({ t.ui.call('wear', 2, 1) }, { false, 'fake' })
  H.eq(t.worn('B'), {})
end)

H.test('qb-inventory: the id and stamp of an own cheap piece do not make it another one', function()
  local t = game()
  H.ok(t.buy(3))
  local own = t.S[1][1].info
  H.ok(t.giveItem(1, 1, 1, forged({ uid = own.uid, stamp = own.stamp })))
  H.ok(t.ui.call('wear', 1, 1))
  H.eq(t.worn('A'), { top = 3 })
end)

H.test('qb-inventory: turning cheap pieces into copies of a dear one gives one piece', function()
  local t = game()
  for li = 1, 3 do H.ok(t.buy(li)) end
  local dear = t.S[1][1].info
  for slot = 2, 3 do H.ok(t.giveItem(1, 2, slot, t.S[1][1].info)) end
  H.ok(t.ui.call('wear', 2, 1))
  H.ok(t.ui.call('takeOff', 2, 'top'))
  local worn = 0
  for src = 1, 2 do
    for slot in pairs({ true, true, true }) do
      if t.S[src][slot] and t.ui.call('wear', src, slot) then
        worn = worn + 1
        t.ui.call('takeOff', src, 'top')
      end
    end
  end
  H.eq({ worn, dear.li }, { 1, 1 })
end)

H.test('qb-inventory: using a forged item does the same as wearing it', function()
  local t = game()
  t.S[1][4] = { name = 'clothing', amount = 1, info = forged(), slot = 4 }
  t.e.spawn(t.S.use, 1, t.S[1][4])
  t.e.advance(2000)
  H.eq(t.worn('A'), {})
end)

H.test('qb-inventory: what players had before is put on record once; what comes later is not', function()
  local t = game()
  local J = t.e.json
  local function it(uid, li) return { name = 'clothing', amount = 1, slot = 1, info = { uid = uid, g = 'm', slot = 'top', coll = 'pack_m1', li = li, tex = 0, label = 'x', description = 'y' } } end
  local tables = {
    players = { { inventory = J.encode({ it('old1', 1), { name = 'bread', amount = 1, slot = 2, info = { uid = 'no' } } }) }, { inventory = 'not json' }, { inventory = '[]' } },
    inventories = { { items = J.encode({ it('old2', 2), it('old1', 9), it('', 3), { name = 'clothing', slot = 4, info = { uid = 'bad', slot = 'wings' } } }) } },
  }
  local asked = 0
  t.e.DB.rows = function(name)
    asked = asked + 1
    return tables[name]
  end
  t.S[1][1] = it('old3', 5)
  local function import()
    local r = t.e.spawn(t.e.Records.import)
    t.e.advance(1000)
    return r.values[1]
  end
  t.db.fail.importDone = 1
  H.no(import())
  H.eq(next(t.db.made), nil, 'all or nothing')
  H.ok(import())
  H.eq({ t.db.made.old1.piece.li, t.db.made.old2.piece.li, t.db.made.old3.piece.li, t.db.made.bad, t.db.made.no }, { 1, 2, 5 })
  H.ok(t.ui.call('wear', 1, 1))
  H.ok(t.ui.call('takeOff', 1, 'top'))
  H.ok(t.ui.call('wear', 1, 1))
  local before = asked
  t.S[2][1] = it('late', 8)
  H.ok(import())
  H.eq(asked, before, 'only once')
  H.eq({ t.ui.call('wear', 2, 1) }, { false, 'fake' })
end)
