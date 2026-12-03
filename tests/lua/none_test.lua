local H = require('harness')
local F = require('fakes')

local function setup()
  local e = H.new()
  e.Config = { MaxOwned = 3 }
  local db = F.db(e)
  local fw = F.framework(e)
  e.load('shared/bridge.lua')
  e.load('bridge/inventory/none.lua')
  e.Bridge.framework = fw.impl
  return e.Bridge.build('inventory', 'none', 'server'), db, e, fw
end

local function piece(uid) return { uid = uid, slot = 'top' } end

H.test('items off: the whole contract', function()
  local b, _, e = setup()
  H.ok(e.Bridge.checkPart('inventory', b, 'server'))
end)

H.test('items off: pieces live in the own table', function()
  local b, db = setup()
  H.ok(b.add(1, piece('a')))
  H.ok(b.add(1, piece('b')))
  H.eq(db.owned.a.char, 'A')
  local list = b.list(1)
  H.eq(#list, 2)
  H.eq(b.get(1, list[1].slot).uid, list[1].piece.uid)
end)

H.test('items off: a number keeps meaning the same piece after another one left', function()
  local b = setup()
  b.add(1, piece('a'))
  b.add(1, piece('b'))
  b.add(1, piece('c'))
  local at = {}
  for _, x in ipairs(b.list(1)) do at[x.piece.uid] = x.slot end
  H.eq(b.take(1, at.a, 'a').uid, 'a')
  H.eq(b.get(1, at.c).uid, 'c')
  H.eq(b.get(1, at.a), nil)
end)

H.test('items off: the same piece cannot be taken twice', function()
  local b = setup()
  b.add(1, piece('a'))
  local slot = b.list(1)[1].slot
  H.ok(b.take(1, slot, 'a'))
  H.eq(b.take(1, slot, 'a'), nil)
end)

H.test('items off: a piece of another character cannot be taken', function()
  local b = setup()
  b.add(1, piece('a'))
  local slot = b.list(1)[1].slot
  b.list(2)
  H.eq(b.take(2, slot, 'a'), nil)
end)

H.test('items off: the limit holds', function()
  local b = setup()
  H.ok(b.canCarry(1, { piece('a'), piece('b'), piece('c') }))
  H.no(b.canCarry(1, { piece('a'), piece('b'), piece('c'), piece('d') }))
  b.add(1, piece('a'))
  b.add(1, piece('b'))
  b.add(1, piece('c'))
  H.no(b.canCarry(1, { piece('d') }))
  H.no(b.add(1, piece('d')))
end)

H.test('items off: nobody loaded owns nothing', function()
  local b, _, _, fw = setup()
  fw.chars[1] = nil
  H.eq(b.list(1), nil)
  H.no(b.add(1, piece('a')))
  H.no(b.canCarry(1, { piece('a') }))
end)
