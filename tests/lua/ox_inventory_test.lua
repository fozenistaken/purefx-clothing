local H = require('harness')

local function same(a, b)
  for k, v in pairs(a) do if b[k] ~= v then return false end end
  for k, v in pairs(b) do if a[k] ~= v then return false end end
  return true
end

local function setup(item)
  local S = { items = {}, slots = 5, max = 1000, log = {}, loaded = true }
  local function weight()
    local n = 0
    for _, x in pairs(S.items) do n = n + (x.metadata.weight or 0) end
    return n
  end
  local def = item == nil and { name = 'clothing', weight = 0, stack = false } or item
  local ox = {
    Items = function(n) return n == 'clothing' and def or nil end,
    GetInventory = function() return S.loaded and { id = 1, slots = S.slots } or nil end,
    AddItem = function(src, name, count, meta, slot)
      S.log[#S.log + 1] = { 'add', src, name, count, slot }
      if slot and S.items[slot] then slot = nil end
      if not slot then
        for i = 1, S.slots do if not S.items[i] then slot = i break end end
      end
      if not slot then return false, 'inventory_full' end
      S.items[slot] = { name = name, slot = slot, count = count, metadata = meta }
      return true, {}
    end,
    RemoveItem = function(_, name, count, meta, slot)
      local x = S.items[slot]
      if not x then return false, 'no_item_in_slot' end
      if x.name ~= name or not same(x.metadata, meta) then
        for i, y in pairs(S.items) do
          if y.name == name and same(y.metadata, meta) then S.items[i] = nil return true end
        end
        return false
      end
      S.items[slot] = nil
      return true
    end,
    GetSlot = function(_, slot) return S.items[slot] end,
    GetSlotsWithItem = function(_, name)
      if not S.loaded then return nil end
      local out = {}
      for _, x in pairs(S.items) do if x.name == name then out[#out + 1] = x end end
      return out
    end,
    CanCarryItem = function(_, _, count, meta)
      local free = 0
      for i = 1, S.slots do if not S.items[i] then free = free + 1 end end
      return free >= count and weight() + (meta.weight or 0) * count <= S.max
    end,
  }
  local e = H.new({ exports = { ox_inventory = ox } })
  e.Config = { ItemName = 'clothing' }
  e.DB = { run = function(list) S.ran = list return true end }
  e.load('shared/bridge.lua')
  e.load('bridge/inventory/ox_inventory.lua')
  return e.Bridge.build('inventory', 'ox_inventory', 'server'), S, e
end

local function piece(uid, weight) return { uid = uid, slot = 'top', li = 1, weight = weight or 100 } end

H.test('ox_inventory has the whole contract', function()
  local b, _, e = setup()
  H.ok(e.Bridge.checkPart('inventory', b, 'server'))
end)

H.test('ox_inventory: ready names the install step', function()
  H.ok((setup()).ready())
  local ok, why = (setup(false)).ready()
  H.no(ok)
  H.ok(why:find('clothing'))
  ok, why = (setup({ name = 'clothing', stack = true })).ready()
  H.no(ok)
  H.ok(why:find('stack'))
end)

H.test('ox_inventory: add, list, get, take', function()
  local b, S = setup()
  H.ok(b.add(1, piece('a'), 3))
  H.eq(S.items[3].metadata.uid, 'a')
  H.eq(b.get(1, 3).uid, 'a')
  H.eq(b.get(1, 4), nil)
  H.eq(b.get(1, 'player:3'), nil)
  H.eq(#b.list(1), 1)
  H.eq(b.list(1)[1].slot, 3)
  H.eq(b.take(1, 3, 'a').uid, 'a')
  H.eq(S.items, {})
end)

H.test('ox_inventory: take with the wrong uid changes nothing', function()
  local b, S = setup()
  b.add(1, piece('a'), 3)
  b.add(1, piece('b'), 4)
  H.eq(b.take(1, 3, 'b'), nil)
  H.ok(S.items[3] and S.items[4])
end)

H.test('ox_inventory: another item in the slot is no piece', function()
  local b, S = setup()
  S.items[1] = { name = 'bread', slot = 1, metadata = { uid = 'a' } }
  S.items[2] = { name = 'clothing', slot = 2, metadata = {} }
  H.eq(b.get(1, 1), nil)
  H.eq(b.get(1, 2), nil)
  H.eq(b.take(1, 1, 'a'), nil)
  H.eq(b.list(1), {})
end)

H.test('ox_inventory: a wished slot that is taken falls back to a free one', function()
  local b, S = setup()
  b.add(1, piece('a'), 3)
  H.ok(b.add(1, piece('b'), 3))
  H.eq(S.items[1].metadata.uid, 'b')
end)

H.test('ox_inventory: can carry counts all pieces together', function()
  local b, S = setup()
  S.max = 250
  H.ok(b.canCarry(1, { piece('a'), piece('b') }))
  H.no(b.canCarry(1, { piece('a'), piece('b'), piece('c') }))
  H.ok(b.canCarry(1, {}))
  S.max, S.slots = 10000, 2
  H.no(b.canCarry(1, { piece('a'), piece('b'), piece('c') }))
end)

H.test('ox_inventory: an inventory that has not loaded is nil, not empty', function()
  local b, S = setup()
  S.loaded = false
  H.eq(b.list(1), nil)
end)

H.test('ox_inventory: commit runs the queries', function()
  local b, S = setup()
  H.ok(b.commit(1, { 'x' }))
  H.eq(S.ran, { 'x' })
end)

H.test('ox_inventory: a wished slot past the pockets is not used', function()
  local b, S = setup()
  for _, slot in ipairs({ 6, 1000, 'player:3' }) do
    S.log = {}
    H.ok(b.add(1, { uid = 'u' .. slot, slot = 'top' }, slot))
    H.eq(S.log[1][5], nil)
  end
  H.ok(b.add(1, { uid = 'last', slot = 'top' }, 5))
  H.eq(S.items[5].metadata.uid, 'last')
end)
