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
