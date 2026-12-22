local H = require('harness')

local ID, NEXT = '20261210-141500', '20261224-090000'

local MOVES = {
  { g = 'm', slot = 11, from = { 'purefx_m1', 5 }, to = { 'purefx_m6', 15 } },
  { g = 'm', slot = 4, from = { 'purefx_m2', 0 }, to = { 'purefx_m2', 3 } },
  { g = 'm', slot = 'p0', from = { 'purefx_m1', 7 }, to = { 'purefx_m9', 8 } },
  { g = 'm', slot = 3, from = { 'purefx_m1', 2 }, to = { 'purefx_m7', 1 } },
}

local function copy(v)
  if type(v) ~= 'table' then return v end
  local out = {}
  for k, x in pairs(v) do out[k] = copy(x) end
  return out
end

local function columns(text)
  local out = {}
  for c in text:gmatch('`([%w_]+)`') do out[#out + 1] = c end
  return out
end

local function sqlFake(tables)
  local S = { tables = tables, log = {}, fail = nil }
  local function rowsOf(name) return assert(S.tables[name], 'no table ' .. name) end
  local function matches(row, where, values, at)
    for part in (where .. ' AND '):gmatch('(.-) AND ') do
      local c = part:match('^`([%w_]+)` IS NULL$')
      if c then
        if row[c] ~= nil then return false end
      else
        local op
        c, op = part:match('^`([%w_]+)` (%S+) %?$')
        assert(c, 'cannot read: ' .. part)
        local v = values[at]
        at = at + 1
        if op == '=' then
          if row[c] ~= v then return false end
        else
          assert(op == 'LIKE')
          if row[c] == nil or not row[c]:find(v:gsub('^%%', ''):gsub('%%$', ''), 1, true) then return false end
        end
      end
    end
    return true
  end
  local function run(q, values)
    S.log[#S.log + 1] = q
    local _, marks = q:gsub('%?', '')
    assert(#(values or {}) == marks, ('%d values for %d marks: %s'):format(#(values or {}), marks, q))
    for i = 1, marks do assert(values[i] ~= nil, 'hole in values: ' .. q) end
    if S.fail and q:find(S.fail) then error('sql: ' .. q, 0) end
    if q:find('^CREATE TABLE') then return {} end
    local cols, name, where = q:match('^SELECT (.-) FROM `([%w_]+)`(.*)$')
    if cols then
      local out = {}
      where = where:match('^ WHERE (.*)$')
      for _, r in ipairs(rowsOf(name)) do
        if not where or matches(r, where, values, 1) then
          local row = {}
          for _, c in ipairs(columns(cols)) do row[c] = r[c] end
          out[#out + 1] = row
        end
      end
      return out
    end
    local set, mark
    local freed, also = q:gsub('= NULL, `parked` = 0 WHERE', '= NULL WHERE')
    name, set, mark, where = freed:match('^UPDATE `([%w_]+)` SET `([%w_]+)` = (%S+) WHERE (.*)$')
    if name then
      assert(mark == '?' or mark == 'NULL', 'cannot run: ' .. q)
      for _, r in ipairs(rowsOf(name)) do
        if matches(r, where, values, mark == '?' and 2 or 1) then
          r[set] = mark == '?' and values[1] or nil
          if also > 0 then r.parked = 0 end
        end
      end
      local used = {}
      for _, r in ipairs(S.tables.purefx_worn) do
        local k = r.slot and r.char_id .. '|' .. r.slot
        assert(not k or not used[k], 'two worn pieces in one slot')
        if k then used[k] = true end
      end
      return {}
    end
    name, where = q:match('^DELETE FROM `([%w_]+)` WHERE (.*)$')
    if name then
      local list = rowsOf(name)
      for i = #list, 1, -1 do
        if matches(list[i], where, values, 1) then table.remove(list, i) end
      end
      return {}
    end
    local rest
    name, cols, rest = q:match('^INSERT INTO `([%w_]+)` %((.-)%) VALUES %b()(.*)$')
    assert(name, 'cannot run: ' .. q)
    local row = {}
    for i, c in ipairs(columns(cols)) do row[c] = values[i] end
    if rest:find('ON DUPLICATE KEY') then
      for _, r in ipairs(rowsOf(name)) do if r.key == row.key and r.kind == row.kind and r.id == row.id then return {} end end
    end
    table.insert(rowsOf(name), row)
    return {}
  end
  S.MySQL = {
    query = { await = run }, update = { await = run }, single = { await = function(q, v) return run(q, v)[1] end }, insert = { await = run },
    transaction = { await = function(list)
      if S.onTransaction then S.onTransaction() end
      local before = copy(S.tables)
      for _, x in ipairs(list) do
        if not pcall(run, x.query, x.values) then
          S.tables = before
          return false
        end
      end
      return true
    end },
  }
  return S
end

local function item(g, slot, coll, li, over)
  local p = { uid = 'u' .. coll .. li, g = g, slot = slot, coll = coll, li = li, tex = 2, label = 'x', description = 'own words' }
  for k, v in pairs(over or {}) do p[k] = v end
  return p
end

local function setup(opts)
  opts = opts or {}
  local J = H.new({}).json
  local files = { ['data/migrations/index.json'] = J.encode(opts.index or { ID }) }
  files['data/migrations/' .. ID .. '.json'] = J.encode({ id = ID, from = 'x', moves = opts.moves or MOVES, slotMoves = opts.slotMoves })
  for k, v in pairs(opts.files or {}) do files[k] = v end
  for k, v in pairs(files) do if v == false then files[k] = nil end end
  local tables = { purefx_worn = {}, purefx_made = {}, purefx_owned = {}, purefx_outfits = {}, purefx_prices = {}, purefx_starter = {}, purefx_moves = {}, purefx_backup = {}, purefx_live = {}, purefx_uniforms = {}, purefx_grants = {}, player_outfits = {},
    ox_inventory = {}, players = {}, player_vehicles = {} }
  for k, rows in pairs(opts.rows or {}) do tables[k] = rows end
  local t = { players = opts.players or 0, J = J, sql = sqlFake(tables) }
  local e = H.new({ files = files, noFiles = true, globals = { MySQL = t.sql.MySQL } })
  t.e = e
  e.GetNumPlayerIndices = function() return t.players end
  if opts.seen then e.globalState['purefx_wardrobe:seen'] = true end
  e.load('config.lua')
  if opts.config then opts.config(e.Config) end
  e.load('shared/locale.lua')
  e.load('shared/pieces.lua')
  e.load('shared/live.lua')
  e.load('shared/bridge.lua')
  e.Bridge.framework = { ensureTable = function() return true end }
  e.Bridge.inventory = { savedIn = function()
    return opts.savedIn or {
      { table = 'ox_inventory', column = 'data', keys = { 'owner', 'name' }, meta = 'metadata' },
      { table = 'players', column = 'inventory', keys = { 'citizenid' }, meta = 'metadata' },
      { table = 'player_vehicles', column = 'trunk', keys = { 'id' }, meta = 'metadata' },
    }
  end, moved = opts.moved }
  e.load('server/db.lua')
  e.load('server/remap.lua')
  function t.run()
    local r = e.spawn(e.Remap.run)
    e.advance(5000)
    return r.values and r.values[1]
  end
  function t.said() return table.concat(e.printed, '\n') end
  function t.rows(name) return t.sql.tables[name] end
  return t
end

local function bag(J, list)
  local out = {}
  for i, p in ipairs(list) do out[i] = { name = 'clothing', slot = i, count = 1, metadata = p } end
  return J.encode(out)
end

local J = H.new({}).json

H.test('move: clothing items get the new collection and number, everything else stays', function()
  local inv = J.encode({
    { name = 'clothing', slot = 1, count = 1, metadata = item('m', 'top', 'purefx_m1', 5) },
    { name = 'clothing', slot = 2, count = 1, metadata = item('m', 'pants', 'PureFX_M2', 0) },
    { name = 'clothing', slot = 3, count = 1, metadata = item('m', 'shoes', '', 7) },
    { name = 'bread', slot = 4, count = 3, metadata = { g = 'm', slot = 'top', coll = 'purefx_m1', li = 5 } },
    { name = 'clothing', slot = 5, count = 1, metadata = item('f', 'top', 'purefx_m1', 5) },
    { name = 'clothing', slot = 6, count = 1, metadata = item('m', 'hat', 'purefx_m1', 7) },
    { name = 'clothing', slot = 7, count = 1, metadata = item('m', 'glasses', 'purefx_m1', 7) },
  })
  local t = setup({ rows = { players = { { citizenid = 'A', inventory = inv }, { citizenid = 'B', inventory = '[]' } } } })
  H.ok(t.run())
  local got = J.decode(t.rows('players')[1].inventory)
  local function at(i) return { got[i].metadata.coll, got[i].metadata.li, got[i].metadata.tex } end
  H.eq(at(1), { 'purefx_m6', 15, 2 })
  H.eq(at(2), { 'purefx_m2', 3, 2 })
  H.eq(at(3), { '', 7, 2 })
  H.eq({ got[4].metadata.coll, got[4].metadata.li, got[4].count }, { 'purefx_m1', 5, 3 })
  H.eq(at(5), { 'purefx_m1', 5, 2 })
  H.eq(at(6), { 'purefx_m9', 8, 2 })
  H.eq(at(7), { 'purefx_m1', 7, 2 })
  H.eq(t.rows('players')[2].inventory, '[]')
  H.eq(t.rows('purefx_moves'), { { id = ID } })
  H.ok(t.said():find(ID, 1, true))
end)

H.test('move: picture and automatic text follow, own text stays', function()
  local t = setup({ rows = { players = {} } })
  local P = t.e.Pieces
  local auto = item('m', 'top', 'purefx_m1', 5, { image = 'nui://old' })
  auto.description = P.describe(auto)
  t.sql.tables.players = { { citizenid = 'A', inventory = bag(J, { auto, item('m', 'top', 'purefx_m1', 5) }) } }
  H.ok(t.run())
  local got = J.decode(t.rows('players')[1].inventory)
  H.eq(got[1].metadata.image, P.image('m', 'purefx_m6', 'jbib', 15))
  H.eq(got[1].metadata.description, P.describe({ coll = 'purefx_m6', li = 15, tex = 2 }))
  H.eq({ got[2].metadata.image, got[2].metadata.description }, { nil, 'own words' })
end)

H.test('move: stashes with and without an owner, trunks', function()
  local data = bag(J, { item('m', 'top', 'purefx_m1', 5) })
  local other = bag(J, { item('m', 'top', 'purefx_m1', 9) })
  local t = setup({ rows = {
    ox_inventory = { { owner = 'A', name = 'locker', data = data }, { owner = 'B', name = 'locker', data = other }, { name = 'locker', data = data },
      { owner = '', name = 'locker', data = other } },
    player_vehicles = { { id = 3, trunk = data }, { id = 4 } },
  } })
  H.ok(t.run())
  local r = t.rows('ox_inventory')
  H.eq(J.decode(r[1].data)[1].metadata.li, 15)
  H.eq(J.decode(r[3].data)[1].metadata.li, 15)
  H.eq({ r[2].data, r[4].data }, { other, other })
  H.eq(J.decode(t.rows('player_vehicles')[1].trunk)[1].metadata.li, 15)
  H.eq(t.rows('player_vehicles')[2].trunk, nil)
end)

H.test('move: two ownerless stashes with one name keep their own contents', function()
  local a, b = bag(J, { item('m', 'top', 'purefx_m1', 5) }), bag(J, { item('m', 'pants', 'purefx_m2', 0) })
  local t = setup({ rows = { ox_inventory = { { name = 'x', data = a }, { name = 'x', data = b } } } })
  H.ok(t.run())
  local r = t.rows('ox_inventory')
  H.eq({ J.decode(r[1].data)[1].metadata.slot, J.decode(r[2].data)[1].metadata.slot }, { 'top', 'pants' })
end)

H.test('move: worn, owned, first outfits and saved outfits', function()
  local t = setup({ rows = {
    purefx_worn = { { uid = 'a', char_id = 'A', slot = 'top', piece = J.encode(item('m', 'top', 'purefx_m1', 5)) },
      { uid = 'b', char_id = 'A', piece = J.encode(item('m', 'pants', 'purefx_m2', 0)) } },
    purefx_owned = { { uid = 'c', char_id = 'A', piece = J.encode(item('m', 'hat', 'purefx_m1', 7)) } },
    purefx_starter = { { char_id = 'A', outfit = J.encode({ item('m', 'top', 'purefx_m1', 5), item('m', 'shoes', '', 1) }) }, { char_id = 'B', outfit = '[]' } },
    purefx_outfits = { { id = 1, model = 'm', pieces = J.encode({ ['11'] = { 'purefx_m1', 5, 1 }, ['3'] = { 'Purefx_m1', 2, 0 }, p0 = { '', -1, 0 }, ['8'] = { '', 15, 0 } }) },
      { id = 2, model = 'f', pieces = J.encode({ ['11'] = { 'purefx_m1', 5, 1 } }) } },
  } })
  H.ok(t.run())
  local function li(name, i, column) return J.decode(t.rows(name)[i][column]) end
  H.eq(li('purefx_worn', 1, 'piece').li, 15)
  H.eq(li('purefx_worn', 2, 'piece').li, 3)
  H.eq(li('purefx_owned', 1, 'piece').coll, 'purefx_m9')
  H.eq(li('purefx_starter', 1, 'outfit')[1].li, 15)
  H.eq(li('purefx_starter', 1, 'outfit')[2].li, 1)
  H.eq(li('purefx_outfits', 1, 'pieces'), { ['11'] = { 'purefx_m6', 15, 1 }, ['3'] = { 'purefx_m7', 1, 0 }, p0 = { '', -1, 0 }, ['8'] = { '', 15, 0 } })
  H.eq(li('purefx_outfits', 2, 'pieces'), { ['11'] = { 'purefx_m1', 5, 1 } })
end)

local function prices(t)
  local out = {}
  for _, r in ipairs(t.rows('purefx_prices')) do out[r.key] = r.price end
  return out
end

H.test('move: price keys, also per colour; category and Rockstar keys stay', function()
  local t = setup({ rows = { purefx_prices = { { key = 'm|purefx_m1|jbib|5', price = 1 }, { key = 'm|purefx_m1|jbib|5|2', price = 2 }, { key = 'cat|m|tops', price = 3 },
    { key = 'm||feet|7', price = 4 }, { key = 'f|purefx_m1|jbib|5', price = 5 }, { key = 'm|purefx_m1|p_head|7', price = 6 } } } })
  H.ok(t.run())
  H.eq(prices(t), { ['m|purefx_m6|jbib|15'] = 1, ['m|purefx_m6|jbib|15|2'] = 2, ['cat|m|tops'] = 3, ['m||feet|7'] = 4, ['f|purefx_m1|jbib|5'] = 5,
    ['m|purefx_m9|p_head|8'] = 6 })
end)

local SWAP = {
  { g = 'm', slot = 11, from = { 'a', 1 }, to = { 'a', 2 } },
  { g = 'm', slot = 11, from = { 'a', 2 }, to = { 'a', 1 } },
}

H.test('move: live changes of a piece go to its new number', function()
  local t = setup({ rows = { purefx_live = { { kind = 'piece', id = 'm:purefx_m1:11:5', data = '{"hidden":true}' }, { kind = 'piece', id = 'm:purefx_m1:11:6', data = '{"job":"fire"}' },
    { kind = 'store', id = 'store:m', data = '{}' } } } })
  H.ok(t.run())
  local ids = {}
  for _, r in ipairs(t.rows('purefx_live')) do if r.kind ~= 'import' then ids[r.id] = r.data end end
  H.eq(ids, { ['m:purefx_m6:11:15'] = '{"hidden":true}', ['m:purefx_m1:11:6'] = '{"job":"fire"}', ['store:m'] = '{}' })
end)

H.test('move: ready uniforms set in game go to the new numbers', function()
  local J = H.new({}).json
  local presets = { value = { police = { { name = 'a', model = 'm', pieces = { top = { 'purefx_m1', 5, 1 }, pants = { '', 3, 0 } } }, { name = 'b', model = 'f', pieces = { top = { 'purefx_m1', 5, 0 } } } } } }
  local t = setup({ rows = { purefx_live = { { kind = 'setting', id = 'roomPresets', data = J.encode(presets) }, { kind = 'setting', id = 'maxBasket', data = '{"value":5}' } } } })
  H.ok(t.run())
  local now
  for _, r in ipairs(t.rows('purefx_live')) do if r.id == 'roomPresets' then now = J.decode(r.data) end end
  H.eq({ now.value.police[1].pieces.top, now.value.police[1].pieces.pants, now.value.police[2].pieces.top }, { { 'purefx_m6', 15, 1 }, { '', 3, 0 }, { 'purefx_m1', 5, 0 } })
  H.eq(t.rows('purefx_backup')[1].tbl, 'purefx_live')
end)

H.test('move: two pieces that change places', function()
  local t = setup({ moves = SWAP, rows = {
    purefx_worn = { { uid = 'x', char_id = 'A', slot = 'top', piece = J.encode(item('m', 'top', 'a', 1)) }, { uid = 'y', char_id = 'B', slot = 'top', piece = J.encode(item('m', 'top', 'a', 2)) } },
    purefx_prices = { { key = 'm|a|jbib|1', price = 10 }, { key = 'm|a|jbib|2', price = 20 } },
  } })
  H.ok(t.run())
  H.eq({ J.decode(t.rows('purefx_worn')[1].piece).li, J.decode(t.rows('purefx_worn')[2].piece).li }, { 2, 1 })
  H.eq(prices(t), { ['m|a|jbib|2'] = 10, ['m|a|jbib|1'] = 20 })
end)

H.test('move: a piece joined with one that stays keeps the price of the one that stays', function()
  local t = setup({ moves = { { g = 'm', slot = 11, from = { 'a', 1 }, to = { 'a', 2 } } },
    rows = { purefx_prices = { { key = 'm|a|jbib|1', price = 10 }, { key = 'm|a|jbib|2', price = 20 } } } })
  H.ok(t.run())
  H.eq(prices(t), { ['m|a|jbib|2'] = 20 })
end)

H.test('move: the game\'s own pieces move only when they are listed', function()
  local function li(moves)
    local t = setup({ moves = moves, rows = { purefx_worn = { { uid = 'x', char_id = 'A', slot = 'shoes', piece = J.encode(item('m', 'shoes', '', 7)) } } } })
    H.ok(t.run())
    return J.decode(t.rows('purefx_worn')[1].piece).li
  end
  H.eq(li(MOVES), 7)
  H.eq(li({ { g = 'm', slot = 6, from = { 'base', 7 }, to = { 'base', 9 } } }), 9)
  H.eq(li({ { g = 'm', slot = 6, from = { '', 7 }, to = { '', 9 } } }), 9)
end)

H.test('move: every changed row is kept in the backup first', function()
  local worn, inv = J.encode(item('m', 'top', 'purefx_m1', 5)), bag(J, { item('m', 'top', 'purefx_m1', 5) })
  local t = setup({ rows = {
    purefx_worn = { { uid = 'a', char_id = 'A', slot = 'top', piece = worn }, { uid = 'b', char_id = 'A', piece = J.encode(item('m', 'top', 'q', 1)) } },
    ox_inventory = { { owner = 'A', name = 'locker', data = inv } },
    purefx_prices = { { key = 'm|purefx_m1|jbib|5', price = 70 } },
  } })
  H.ok(t.run())
  local by = {}
  for _, r in ipairs(t.rows('purefx_backup')) do by[r.tbl] = r end
  H.eq(#t.rows('purefx_backup'), 3)
  H.eq({ by.purefx_worn.move_id, J.decode(by.purefx_worn.row_key), by.purefx_worn.col, by.purefx_worn.old }, { ID, { uid = 'a' }, 'piece', worn })
  H.eq({ J.decode(by.ox_inventory.row_key), by.ox_inventory.old }, { { owner = 'A', name = 'locker' }, inv })
  H.eq({ J.decode(by.purefx_prices.row_key), by.purefx_prices.old }, { { key = 'm|purefx_m1|jbib|5' }, '70' })
end)

H.test('move: each file runs once', function()
  local rows = { purefx_worn = { { uid = 'x', char_id = 'A', slot = 'top', piece = J.encode(item('m', 'top', 'a', 1)) } } }
  local t = setup({ moves = SWAP, rows = rows })
  H.ok(t.run())
  H.ok(t.run())
  H.eq(J.decode(t.rows('purefx_worn')[1].piece).li, 2)
  t = setup({ moves = SWAP, players = 5, rows = { purefx_moves = { { id = ID } }, purefx_worn = copy(rows.purefx_worn) } })
  H.ok(t.run(), 'a file that ran keeps nothing closed')
end)

local SECOND = { ['data/migrations/' .. NEXT .. '.json'] = J.encode({ id = NEXT, moves = { { g = 'm', slot = 11, from = { 'purefx_m6', 15 }, to = { 'purefx_m8', 1 } } } }) }

H.test('move: several files run oldest first, whatever order the index has', function()
  local t = setup({ index = { NEXT, ID }, files = SECOND, rows = { purefx_worn = { { uid = 'x', char_id = 'A', slot = 'top', piece = J.encode(item('m', 'top', 'purefx_m1', 5)) } } } })
  H.ok(t.run())
  H.eq(J.decode(t.rows('purefx_worn')[1].piece).coll, 'purefx_m8')
  H.eq(t.rows('purefx_moves'), { { id = ID }, { id = NEXT } })
end)

H.test('move: an id listed twice runs once', function()
  local t = setup({ index = { ID, ID }, moves = SWAP, rows = { purefx_worn = { { uid = 'x', char_id = 'A', slot = 'top', piece = J.encode(item('m', 'top', 'a', 1)) } } } })
  H.ok(t.run())
  H.eq(J.decode(t.rows('purefx_worn')[1].piece).li, 2)
  H.eq(#t.rows('purefx_moves'), 1)
end)

H.test('move: a failed file changes nothing and the later ones wait', function()
  local row = J.encode(item('m', 'top', 'purefx_m1', 5))
  local t = setup({ index = { ID, NEXT }, files = SECOND, rows = { purefx_worn = { { uid = 'x', char_id = 'A', slot = 'top', piece = row } } } })
  t.sql.fail = 'INTO `purefx_moves`'
  H.no(t.run())
  H.eq({ t.rows('purefx_worn')[1].piece, #t.rows('purefx_backup'), #t.rows('purefx_moves') }, { row, 0, 0 })
  H.ok(t.said():find(ID, 1, true))
  H.no(t.said():find(NEXT, 1, true))
end)

H.test('move: a database error while reading is a refusal, not a crash', function()
  for _, where in ipairs({ 'purefx_moves', 'ox_inventory' }) do
    local t = setup()
    t.sql.fail = 'FROM `' .. where .. '`'
    H.no(t.run() ~= false, where)
  end
end)

H.test('move: refused with players online or after players were on', function()
  for _, o in ipairs({ { players = 1 }, { seen = true } }) do
    o.rows = { purefx_worn = { { uid = 'x', char_id = 'A', slot = 'top', piece = J.encode(item('m', 'top', 'purefx_m1', 5)) } } }
    local t = setup(o)
    H.no(t.run())
    H.eq(J.decode(t.rows('purefx_worn')[1].piece).li, 5)
    H.eq(#t.rows('purefx_moves'), 0)
    H.ok(t.said():lower():find('restart the whole server', 1, true))
  end
end)

H.test('move: a player who is online without a join seen here is enough to refuse', function()
  local t = setup()
  t.players = 1
  H.no(t.run())
  H.ok(t.said():find('Restart the whole server', 1, true))
  H.eq(#t.sql.log, 1)
end)

H.test('move: a player who gets in while a file is read stops it', function()
  local t = setup({ rows = { purefx_worn = { { uid = 'x', char_id = 'A', slot = 'top', piece = J.encode(item('m', 'top', 'purefx_m1', 5)) } } } })
  local read = t.e.MySQL.query.await
  t.e.MySQL.query.await = function(q, v)
    if q:find('purefx_prices') then t.players = 1 end
    return read(q, v)
  end
  H.no(t.run())
  H.eq(#t.rows('purefx_moves'), 0)
end)

H.test('move: joining and starting with players leaves a mark for the server run', function()
  local t = setup({ index = {} })
  H.eq(t.e.globalState['purefx_wardrobe:seen'], nil)
  t.e.fire('playerJoining', 1)
  H.ok(t.e.globalState['purefx_wardrobe:seen'])
  H.ok(setup({ index = {}, players = 2 }).e.globalState['purefx_wardrobe:seen'])
end)

H.test('move: players who connect wait until the files are applied', function()
  local t = setup()
  local d, held, let = {}, 0, 0
  d.defer = function() held = held + 1 end
  d.done = function() let = let + 1 end
  t.e.fire('playerConnecting', 1, 'x', nil, d)
  H.eq({ held, let }, { 0, 0 })
  t.sql.onTransaction = function()
    t.sql.onTransaction = nil
    t.e.fire('playerConnecting', 1, 'x', nil, d)
    t.e.advance(1000)
    H.eq({ held, let }, { 1, 0 })
  end
  H.ok(t.run())
  t.e.advance(1000)
  H.eq({ held, let }, { 1, 1 })
end)

H.test('move: a failed run lets players in again', function()
  local t = setup()
  t.sql.fail = 'FROM `purefx_moves`'
  t.run()
  local held = 0
  t.e.fire('playerConnecting', 1, 'x', nil, { defer = function() held = held + 1 end, done = function() end })
  H.eq(held, 0)
end)

H.test('move: no index, an empty one: opens at once and reads nothing', function()
  for _, o in ipairs({ { files = { ['data/migrations/index.json'] = false } }, { index = {} } }) do
    o.players = 8
    local t = setup(o)
    H.ok(t.run())
    H.eq(#t.sql.log, 0)
    H.eq(t.said(), '')
  end
end)

H.test('move: files that cannot be trusted are refused whole', function()
  local good = MOVES[1]
  local function with(over)
    local m = copy(good)
    for k, v in pairs(over) do m[k] = v end
    return J.encode({ id = ID, moves = { MOVES[2], m } })
  end
  local bad = {
    missing = false, broken = '{', noMoves = J.encode({ id = ID }), otherId = J.encode({ id = NEXT, moves = {} }),
    gender = with({ g = 'x' }), slot = with({ slot = 12 }), prop = with({ slot = 'p3' }), slotText = with({ slot = 'top' }), half = with({ slot = 1.5 }),
    from = with({ from = { 'a' } }), to = with({ to = { 'a', -1 } }), name = with({ to = { "a'b", 1 } }), index = with({ from = { 'a', 5000 } }),
    twice = J.encode({ id = ID, moves = { good, { g = 'm', slot = 11, from = { 'PUREFX_M1', 5 }, to = { 'z', 1 } } } }),
  }
  for why, text in pairs(bad) do
    local t = setup({ files = { ['data/migrations/' .. ID .. '.json'] = text },
      rows = { purefx_worn = { { uid = 'x', char_id = 'A', slot = 'pants', piece = J.encode(item('m', 'pants', 'purefx_m2', 0)) } } } })
    H.no(t.run() ~= false, why)
    H.eq(J.decode(t.rows('purefx_worn')[1].piece).li, 0, why)
    H.ok(t.said():find(ID, 1, true), why)
  end
end)

H.test('move: an index that cannot be read or names something else closes the script', function()
  for _, text in ipairs({ '{', '"x"', '["../x"]', '[5]', '{"a":"' .. ID .. '"}' }) do
    local t = setup({ files = { ['data/migrations/index.json'] = text } })
    H.no(t.run() ~= false, text)
    H.ok(t.said():find('index.json', 1, true), text)
  end
end)

H.test('move: a row that cannot be read is named and left alone', function()
  local t = setup({ rows = {
    players = { { citizenid = 'BAD1', inventory = '[{"name":"clothing"' }, { citizenid = 'A', inventory = bag(J, { item('m', 'top', 'purefx_m1', 5) }) } },
    purefx_worn = { { uid = 'BAD2', char_id = 'A', piece = '{' } },
  } })
  H.ok(t.run())
  H.eq(t.rows('players')[1].inventory, '[{"name":"clothing"')
  H.eq(J.decode(t.rows('players')[2].inventory)[1].metadata.li, 15)
  H.ok(t.said():find('BAD1') and t.said():find('BAD2'))
end)

H.test('move: odd items and pieces are left alone', function()
  local list = { { name = 'clothing' }, { name = 'clothing', metadata = {} }, { name = 'clothing', metadata = { g = 'm', slot = 'nothing', coll = 'purefx_m1', li = 5 } },
    { name = 'clothing', metadata = { g = 'm', slot = 'top', coll = 5, li = 5 } }, { name = 'clothing', metadata = { g = 'm', slot = 'top', coll = 'purefx_m1', li = 'x' } } }
  local text = J.encode(list)
  local t = setup({ rows = { players = { { citizenid = 'A', inventory = text } }, purefx_outfits = { { id = 1, model = 'm', pieces = '{"11":5,"4":["purefx_m2"]}' } } } })
  H.ok(t.run())
  H.eq(t.rows('players')[1].inventory, text)
end)

H.test('move: another inventory keeps its pieces under another name', function()
  local inv = J.encode({ { name = 'clothing', slot = 1, info = item('m', 'top', 'purefx_m1', 5) } })
  local t = setup({ savedIn = { { table = 'players', column = 'inventory', keys = { 'citizenid' }, meta = 'info' } }, rows = { players = { { citizenid = 'A', inventory = inv } } } })
  H.ok(t.run())
  H.eq(J.decode(t.rows('players')[1].inventory)[1].info.li, 15)
end)

H.test('move: an inventory that keeps stashes in memory is told after the database has them', function()
  local told = 0
  local t = setup({ moved = function() told = told + 1 end })
  H.ok(t.run())
  H.eq(told, 1)
  local refused = setup({ moved = function() told = told + 1 end })
  refused.sql.fail = 'INTO `purefx_moves`'
  refused.run()
  H.eq(told, 1)
end)

H.test('move: an inventory with one item per row, and bags inside bags', function()
  local deep = { savedIn = { { table = 'character_inventory', column = 'metadata', keys = { 'charId', 'slot' }, deep = true, like = '%"coll"%' } } }
  deep.rows = { character_inventory = {
    { charId = 1, slot = 1, metadata = J.encode(item('m', 'top', 'purefx_m1', 5)) },
    { charId = 1, slot = 2, metadata = J.encode({ items = { ['1'] = { item = 'x', metadata = item('m', 'top', 'purefx_m1', 5) } } }) },
  } }
  local t = setup(deep)
  H.ok(t.run())
  H.eq(J.decode(t.rows('character_inventory')[1].metadata).li, 15)
  H.eq(J.decode(t.rows('character_inventory')[2].metadata).items['1'].metadata.li, 15)
end)

H.test('move: an inventory that must read again keeps the clothing closed until the next start', function()
  local t = setup({ moved = function() return 'restart' end })
  H.no(t.run())
  H.ok(t.run())
end)

H.test('move: a uniform in the config that uses a moved piece is named', function()
  local t = setup({ config = function(c)
    c.RoomPresets = { police = {
      { name = 'Patrol', model = 'm', pieces = { top = { 'purefx_m1', 5, 0 } } },
      { name = 'Arms', model = 'm', pieces = { arms = { 'purefx_m1', 2, 0 } } },
      { name = 'Fine', model = 'f', pieces = { top = { 'purefx_m1', 5, 0 } } },
    } }
  end })
  H.ok(t.run())
  H.ok(t.said():find('Patrol') and t.said():find('Arms'))
  H.no(t.said():find('Fine'))
end)

local COAT = { g = 'm', slot = 11, from = { 'purefx_m1', 6 }, toSlot = 9, to = { 'purefx_m1', 0 } }
local GLOVES = { ['data/gloves_m.json'] = '[{"c":"purefx_g","l":3}]' }

local function change(slot, coll, li, toSlot, toColl, toLi) return { g = 'm', slot = slot, from = { coll, li }, toSlot = toSlot, to = { toColl, toLi } } end

local function slotSetup(list, rows, over)
  local o = { moves = {}, slotMoves = list, rows = rows }
  for k, v in pairs(over or {}) do o[k] = v end
  return setup(o)
end

local function wornRow(uid, p, slot, char) return { uid = uid, char_id = char or 'A', slot = slot, piece = J.encode(p), parked = 0 } end

local function worn(t, uid)
  for _, r in ipairs(t.rows('purefx_worn')) do
    if r.uid == uid then return r, J.decode(r.piece) end
  end
end

H.test('slot: an item goes to the new slot with everything that hangs on it', function()
  local t = slotSetup({ COAT })
  local P = t.e.Pieces
  local auto = item('m', 'top', 'purefx_m1', 6, { image = 'nui://old', label = P.CAT.tops.label, shirt = 'bu', shirtTex = 1, weight = 450 })
  auto.description = P.describe(auto)
  t.sql.tables.players = { { citizenid = 'A', inventory = bag(J, { auto, item('m', 'top', 'PureFX_M1', 6), item('m', 'top', 'purefx_m1', 7), item('f', 'top', 'purefx_m1', 6) }) } }
  H.ok(t.run())
  local got = J.decode(t.rows('players')[1].inventory)
  H.eq(got[1].metadata, { uid = auto.uid, g = 'm', slot = 'vest', coll = 'purefx_m1', li = 0, tex = 2, weight = 450, label = P.CAT.vests.label,
    description = P.describe({ coll = 'purefx_m1', li = 0, tex = 2 }), image = P.image('m', 'purefx_m1', 'task', 0) })
  H.eq(got[2].metadata, { uid = 'uPureFX_M16', g = 'm', slot = 'vest', coll = 'purefx_m1', li = 0, tex = 2, label = 'x', description = 'own words' })
  H.eq({ got[3].metadata.slot, got[3].metadata.li, got[4].metadata.slot, got[4].metadata.li }, { 'top', 7, 'top', 6 })
  H.eq(t.rows('purefx_moves'), { { id = ID } })
end)

H.test('slot: a piece that becomes a top gets the undershirt choice of a new top', function()
  local t = slotSetup({ change(9, 'a', 1, 11, 'a', 2) }, { purefx_owned = { { uid = 'x', char_id = 'A', piece = J.encode(item('m', 'vest', 'a', 1)) } } })
  H.ok(t.run())
  local p = J.decode(t.rows('purefx_owned')[1].piece)
  H.eq({ p.slot, p.li, p.shirt, p.shirtTex }, { 'top', 2, 'auto', 0 })
end)

H.test('slot: hats become masks and the other way round', function()
  local t = slotSetup({ change('p0', 'a', 1, 1, 'a', 4), change(1, 'a', 2, 'p0', 'a', 5) },
    { players = { { citizenid = 'A', inventory = bag(J, { item('m', 'hat', 'a', 1), item('m', 'mask', 'a', 2), item('m', 'hat', 'a', 2) }) } } })
  H.ok(t.run())
  local got = J.decode(t.rows('players')[1].inventory)
  local function at(i) return { got[i].metadata.slot, got[i].metadata.li } end
  H.eq({ at(1), at(2), at(3) }, { { 'mask', 4 }, { 'hat', 5 }, { 'hat', 2 } })
end)

H.test('slot: the hands slot is gloves for a listed glove, a decal for the rest', function()
  local t = slotSetup({ change(11, 'a', 1, 10, 'purefx_g', 3), change(11, 'a', 2, 10, 'purefx_g', 4) },
    { players = { { citizenid = 'A', inventory = bag(J, { item('m', 'top', 'a', 1), item('m', 'top', 'a', 2) }) } } }, { files = GLOVES })
  H.ok(t.run())
  local got = J.decode(t.rows('players')[1].inventory)
  H.eq({ got[1].metadata.slot, got[2].metadata.slot }, { 'gloves', 'decal' })
end)

H.test('slot: an item that became an undershirt stays as it was and is told', function()
  local text = bag(J, { item('m', 'top', 'a', 1) })
  local t = slotSetup({ change(11, 'a', 1, 8, 'a', 4) }, { players = { { citizenid = 'A', inventory = text } }, purefx_worn = { wornRow('x', item('m', 'top', 'a', 1), 'top') } })
  H.ok(t.run())
  H.eq(t.rows('players')[1].inventory, text)
  local r, p = worn(t, 'x')
  H.eq({ r.slot, p.slot, p.li }, { 'top', 'top', 1 })
  H.ok(t.said():find('2 clothing items', 1, true))
end)

H.test('slot: a worn piece is worn in the new slot', function()
  local t = slotSetup({ COAT }, { purefx_worn = { wornRow('x', item('m', 'top', 'purefx_m1', 6), 'top'), wornRow('y', item('m', 'vest', 'q', 1), 'vest', 'B') } })
  H.ok(t.run())
  local r, p = worn(t, 'x')
  H.eq({ r.slot, r.parked, p.slot, p.li }, { 'vest', 0, 'vest', 0 })
  r = worn(t, 'y')
  H.eq({ r.slot, r.parked }, { 'vest', 0 })
end)

H.test('slot: a taken slot keeps its piece, the moved one waits to go back to the player', function()
  local t = slotSetup({ COAT }, { purefx_worn = { wornRow('x', item('m', 'top', 'purefx_m1', 6), 'top'), wornRow('y', item('m', 'vest', 'q', 1), 'vest') } })
  H.ok(t.run())
  local r, p = worn(t, 'x')
  H.eq({ r.slot, r.parked, p.slot, p.coll, p.li }, { nil, 1, 'vest', 'purefx_m1', 0 })
  r, p = worn(t, 'y')
  H.eq({ r.slot, r.parked, p.li }, { 'vest', 0, 1 })
  H.eq(#t.rows('purefx_worn'), 2)
  H.ok(t.said():find('1 worn pieces moved to a slot that already had one', 1, true))
end)

H.test('slot: gloves and decals push each other off too', function()
  local t = slotSetup({ change(11, 'a', 1, 10, 'purefx_g', 3) }, { purefx_worn = { wornRow('x', item('m', 'top', 'a', 1), 'top'), wornRow('y', item('m', 'decal', 'q', 1), 'decal') } }, { files = GLOVES })
  H.ok(t.run())
  local r, p = worn(t, 'x')
  H.eq({ r.slot, r.parked, p.slot }, { nil, 1, 'gloves' })
  H.eq(worn(t, 'y').slot, 'decal')
end)

H.test('slot: two worn pieces can change slots with each other', function()
  local t = slotSetup({ change(11, 'a', 1, 9, 'a', 1), change(9, 'a', 1, 11, 'a', 1) },
    { purefx_worn = { wornRow('x', item('m', 'top', 'a', 1), 'top'), wornRow('y', item('m', 'vest', 'a', 1), 'vest') } })
  H.ok(t.run())
  local r, p = worn(t, 'x')
  H.eq({ r.slot, p.slot }, { 'vest', 'vest' })
  r, p = worn(t, 'y')
  H.eq({ r.slot, p.slot, p.shirt }, { 'top', 'top', 'auto' })
end)

H.test('slot: two pieces that want one slot: one is worn, the other waits', function()
  local t = slotSetup({ change(11, 'a', 1, 9, 'a', 1), change(7, 'a', 1, 9, 'a', 2) },
    { purefx_worn = { wornRow('y', item('m', 'chain', 'a', 1), 'chain'), wornRow('x', item('m', 'top', 'a', 1), 'top') } })
  H.ok(t.run())
  local r = worn(t, 'x')
  H.eq({ r.slot, r.parked }, { 'vest', 0 })
  r = worn(t, 'y')
  H.eq({ r.slot, r.parked }, { nil, 1 })
end)

H.test('slot: pieces on their way back only change their data', function()
  local t = slotSetup({ COAT }, { purefx_worn = { wornRow('x', item('m', 'top', 'purefx_m1', 6)) } })
  H.ok(t.run())
  local r, p = worn(t, 'x')
  H.eq({ r.slot, r.parked, p.slot, p.li }, { nil, 0, 'vest', 0 })
end)

H.test('slot: the backup keeps the old worn slot', function()
  local old = item('m', 'top', 'purefx_m1', 6)
  local t = slotSetup({ COAT }, { purefx_worn = { wornRow('x', old, 'top'), wornRow('y', item('m', 'vest', 'q', 1), 'vest') } })
  H.ok(t.run())
  local by = {}
  for _, r in ipairs(t.rows('purefx_backup')) do
    H.eq({ r.tbl, J.decode(r.row_key), r.move_id }, { 'purefx_worn', { uid = 'x' }, ID })
    by[r.col] = r.old
  end
  H.eq(by, { piece = J.encode(old), slot = 'top', parked = '0' })
end)

H.test('slot: a failed file leaves the worn slots as they were', function()
  local t = slotSetup({ COAT }, { purefx_worn = { wornRow('x', item('m', 'top', 'purefx_m1', 6), 'top') } })
  t.sql.fail = 'INTO `purefx_moves`'
  H.no(t.run())
  local r, p = worn(t, 'x')
  H.eq({ r.slot, p.slot, #t.rows('purefx_backup') }, { 'top', 'top', 0 })
end)

H.test('slot: owned pieces and other bags', function()
  local t = slotSetup({ COAT }, {
    purefx_owned = { { uid = 'c', char_id = 'A', piece = J.encode(item('m', 'top', 'purefx_m1', 6)) } },
    character_inventory = { { charId = 1, slot = 1, metadata = J.encode({ items = { ['1'] = { metadata = item('m', 'top', 'purefx_m1', 6) } } }) } },
  }, { savedIn = { { table = 'character_inventory', column = 'metadata', keys = { 'charId', 'slot' }, deep = true, like = '%"coll"%' } } })
  H.ok(t.run())
  H.eq(J.decode(t.rows('purefx_owned')[1].piece).slot, 'vest')
  H.eq(J.decode(t.rows('character_inventory')[1].metadata).items['1'].metadata.slot, 'vest')
end)

H.test('slot: a first outfit gives the moved piece first, so the one that was there stays on', function()
  local function outfit(list)
    local t = slotSetup({ COAT }, { purefx_starter = { { char_id = 'A', outfit = J.encode(list) } } })
    H.ok(t.run())
    local out = {}
    for i, p in ipairs(J.decode(t.rows('purefx_starter')[1].outfit)) do out[i] = p.slot .. p.li end
    return out
  end
  H.eq(outfit({ item('m', 'pants', 'q', 1), item('m', 'vest', 'q', 2), item('m', 'top', 'purefx_m1', 6) }), { 'vest0', 'pants1', 'vest2' })
  H.eq(outfit({ item('m', 'pants', 'q', 1), item('m', 'vest', 'q', 2) }), { 'pants1', 'vest2' })
end)

local function looked(list, look, over)
  local t = slotSetup(list, { purefx_outfits = { { id = 7, model = 'm', pieces = J.encode(look) } } }, over)
  H.ok(t.run())
  return J.decode(t.rows('purefx_outfits')[1].pieces), t.said()
end

H.test('slot: a saved outfit wears the piece in the new slot and leaves the old one empty', function()
  H.eq(looked({ change(4, 'a', 1, 9, 'a', 2) }, { ['4'] = { 'A', 1, 3 }, ['9'] = { '', 0, 0 }, ['8'] = { '', 15, 0 } }), { ['4'] = { '', 61, 0 }, ['9'] = { 'a', 2, 3 }, ['8'] = { '', 15, 0 } })
  H.eq(looked({ change(4, 'a', 1, 9, 'a', 2) }, { ['4'] = { 'a', 1, 3 } }), { ['4'] = { '', 61, 0 }, ['9'] = { 'a', 2, 3 } })
end)

H.test('slot: a saved outfit without its top shows the bare arms', function()
  H.eq(looked({ COAT }, { ['11'] = { 'purefx_m1', 6, 1 }, ['3'] = { '', 4, 0 }, ['9'] = { '', 0, 0 } }), { ['11'] = { '', 15, 0 }, ['3'] = { '', 15, 0 }, ['9'] = { 'purefx_m1', 0, 1 } })
end)

H.test('slot: a saved outfit with a piece in the new slot keeps that one', function()
  local got, said = looked({ change(4, 'a', 1, 9, 'a', 2) }, { ['4'] = { 'a', 1, 3 }, ['9'] = { 'q', 5, 0 } })
  H.eq(got, { ['4'] = { '', 61, 0 }, ['9'] = { 'q', 5, 0 } })
  H.ok(said:find('outfits 7', 1, true))
end)

H.test('slot: saved outfits and the undershirt, arms and hats', function()
  H.eq(looked({ change(8, 'a', 1, 4, 'a', 2) }, { ['8'] = { 'a', 1, 0 }, ['4'] = { '', 61, 0 } }), { ['8'] = { '', 15, 0 }, ['4'] = { 'a', 2, 0 } })
  H.eq(looked({ change(4, 'a', 2, 8, 'a', 1) }, { ['8'] = { '', 15, 0 }, ['4'] = { 'a', 2, 1 } }), { ['8'] = { 'a', 1, 1 }, ['4'] = { '', 61, 0 } })
  H.eq(looked({ change('p0', 'a', 1, 1, 'a', 2) }, { p0 = { 'a', 1, 0 }, ['1'] = { '', 0, 0 } }), { p0 = { '', -1, 0 }, ['1'] = { 'a', 2, 0 } })
  H.eq(looked({ change(1, 'a', 2, 'p0', 'a', 1) }, { p0 = { '', -1, 0 }, ['1'] = { 'a', 2, 0 } }), { p0 = { 'a', 1, 0 }, ['1'] = { '', 0, 0 } })
  H.eq(looked({ change(3, 'a', 2, 11, 'a', 1) }, { ['3'] = { 'a', 2, 0 }, ['11'] = { '', 15, 0 } }), { ['3'] = { '', 15, 0 }, ['11'] = { 'a', 1, 0 } })
end)

H.test('slot: pieces of one saved outfit that change slots with each other, and two that want one slot', function()
  H.eq(looked({ change(11, 'a', 1, 9, 'a', 1), change(9, 'a', 1, 11, 'a', 1) }, { ['11'] = { 'a', 1, 1 }, ['9'] = { 'a', 1, 2 }, ['3'] = { '', 4, 0 } }),
    { ['11'] = { 'a', 1, 2 }, ['9'] = { 'a', 1, 1 }, ['3'] = { '', 4, 0 } })
  local got, said = looked({ change(4, 'a', 1, 9, 'a', 1), change(7, 'a', 1, 9, 'a', 2) }, { ['4'] = { 'a', 1, 0 }, ['7'] = { 'a', 1, 0 } })
  H.eq(got, { ['4'] = { '', 61, 0 }, ['7'] = { '', 0, 0 }, ['9'] = { 'a', 1, 0 } })
  H.ok(said:find('outfits 7', 1, true))
end)

H.test('slot: only the bare part of the game counts as empty', function()
  for _, v in ipairs({ { 'q', 0, 0 }, { '', 5, 0 } }) do
    H.eq(looked({ change(4, 'a', 1, 9, 'a', 2) }, { ['4'] = { 'a', 1, 3 }, ['9'] = v }), { ['4'] = { '', 61, 0 }, ['9'] = v })
  end
end)

H.test('slot: of several pieces for one part the lowest old part wins', function()
  local list, look = {}, {}
  for _, c in ipairs({ 1, 4, 5, 6, 7 }) do
    list[#list + 1] = change(c, 'a', 1, 9, 'a', c)
    look[tostring(c)] = { 'a', 1, 0 }
  end
  H.eq(looked(list, look)['9'], { 'a', 1, 0 })
end)

H.test('slot: arms change only with a top that moved away, and are never added', function()
  H.eq(looked({ change(4, 'a', 1, 9, 'a', 2) }, { ['4'] = { 'a', 1, 0 }, ['11'] = { '', 15, 0 }, ['3'] = { 'q', 4, 0 } })['3'], { 'q', 4, 0 })
  H.eq(looked({ COAT }, { ['11'] = { 'purefx_m1', 6, 0 } })['3'], nil)
end)

H.test('move: gloves stay gloves when only their number changes', function()
  local t = setup({ moves = { { g = 'm', slot = 10, from = { 'a', 1 }, to = { 'a', 2 } } }, rows = { players = { { citizenid = 'A', inventory = bag(J, { item('m', 'gloves', 'a', 1), item('m', 'decal', 'a', 1) }) } } } })
  H.ok(t.run())
  local got = J.decode(t.rows('players')[1].inventory)
  H.eq({ got[1].metadata.slot, got[1].metadata.li, got[2].metadata.slot }, { 'gloves', 2, 'decal' })
end)

H.test('slot: a saved outfit stays whole when the new slot is none of its parts', function()
  local look = { ['11'] = { 'purefx_m1', 6, 1 }, ['9'] = { '', 0, 0 } }
  H.eq(looked({ change(11, 'purefx_m1', 6, 2, 'a', 1) }, look), look)
end)

H.test('slot: the other ped keeps its outfits', function()
  local t = slotSetup({ COAT }, { purefx_outfits = { { id = 1, model = 'f', pieces = J.encode({ ['11'] = { 'purefx_m1', 6, 1 } }) } } })
  H.ok(t.run())
  H.eq(J.decode(t.rows('purefx_outfits')[1].pieces), { ['11'] = { 'purefx_m1', 6, 1 } })
end)

H.test('slot: price keys get the new prefix, also per colour', function()
  local t = slotSetup({ COAT, change('p0', 'a', 1, 1, 'a', 2), change(11, 'a', 3, 3, 'a', 4) }, { purefx_prices = { { key = 'm|purefx_m1|jbib|6', price = 1 }, { key = 'm|purefx_m1|jbib|6|2', price = 2 },
    { key = 'm|a|p_head|1', price = 3 }, { key = 'm|a|jbib|3', price = 4 }, { key = 'm|purefx_m1|jbib|7', price = 5 } } })
  H.ok(t.run())
  H.eq(prices(t), { ['m|purefx_m1|task|0'] = 1, ['m|purefx_m1|task|0|2'] = 2, ['m|a|berd|2'] = 3, ['m|a|jbib|3'] = 4, ['m|purefx_m1|jbib|7'] = 5 })
end)

H.test('slot: moves and slot changes of one file run together, each on the old place', function()
  local t = slotSetup({ change(11, 'a', 1, 9, 'a', 5) }, { players = { { citizenid = 'A', inventory = bag(J, { item('m', 'top', 'a', 1), item('m', 'top', 'a', 2), item('m', 'vest', 'a', 5) }) } } },
    { moves = { { g = 'm', slot = 11, from = { 'a', 2 }, to = { 'a', 1 } }, { g = 'm', slot = 9, from = { 'a', 5 }, to = { 'a', 6 } } } })
  H.ok(t.run())
  local got = J.decode(t.rows('players')[1].inventory)
  local function at(i) return got[i].metadata.slot .. got[i].metadata.li end
  H.eq({ at(1), at(2), at(3) }, { 'vest5', 'top1', 'vest6' })
end)

H.test('slot: files that cannot be trusted are refused whole', function()
  local function file(list, moves) return J.encode({ id = ID, moves = moves or {}, slotMoves = list }) end
  local function with(over)
    local m = copy(COAT)
    for k, v in pairs(over) do m[k] = v end
    return file({ m })
  end
  local bad = {
    list = J.encode({ id = ID, moves = {}, slotMoves = 'x' }), row = file({ 5 }), noTo = with({ toSlot = 'top' }), far = with({ toSlot = 12 }), prop = with({ toSlot = 'p3' }),
    same = with({ toSlot = 11 }), from = with({ from = { 'a' } }), to = with({ to = { 'a', -1 } }), gender = with({ g = 'x' }),
    twice = file({ COAT, change(11, 'PUREFX_M1', 6, 4, 'z', 1) }), both = file({ COAT }, { { g = 'm', slot = 11, from = { 'PureFX_m1', 6 }, to = { 'z', 1 } } }),
    missing = J.encode({ id = ID, moves = {}, slotMoves = { { g = 'm', slot = 11, from = { 'purefx_m1', 6 }, to = { 'purefx_m1', 0 } } } }),
    noMoves = J.encode({ id = ID, slotMoves = { COAT } }),
  }
  for why, text in pairs(bad) do
    local t = setup({ files = { ['data/migrations/' .. ID .. '.json'] = text }, rows = { purefx_worn = { wornRow('x', item('m', 'top', 'purefx_m1', 6), 'top') } } })
    H.no(t.run() ~= false, why)
    H.eq(worn(t, 'x').slot, 'top', why)
    H.ok(t.said():find(ID, 1, true), why)
  end
end)

H.test('slot: a uniform in the config is named with the slot it needs now', function()
  local t = slotSetup({ COAT, change(11, 'a', 1, 8, 'a', 2), change(11, 'a', 3, 2, 'a', 4) }, nil, { config = function(c)
    c.RoomPresets = { police = {
      { name = 'Patrol', model = 'm', pieces = { top = { 'purefx_m1', 6, 1 } } },
      { name = 'Under', model = 'm', pieces = { top = { 'a', 1 } } },
      { name = 'Odd', model = 'm', pieces = { top = { 'a', 3 } } },
    } }
  end })
  H.ok(t.run())
  H.ok(t.said():find("take out top, add vest = { 'purefx_m1', 0, 1 }", 1, true))
  H.ok(t.said():find("take out top, add undershirt = { 'a', 2, 0 }", 1, true))
  H.ok(t.said():find("'Odd' uses a moved piece, take out top", 1, true))
end)

H.test('move: the status says why the clothing is closed, and nothing when it is open', function()
  local function status(t)
    t.run()
    local s = t.e.Remap.status()
    return { s.why, s.id, s.detail ~= nil }
  end
  H.eq(status(setup()), { nil, nil, false })
  H.eq(status(setup({ players = 1 })), { 'move_players', nil, false })
  H.eq(status(setup({ files = { ['data/migrations/index.json'] = 'x' } })), { 'move_list', nil, false })
  H.eq(status(setup({ files = { ['data/migrations/' .. ID .. '.json'] = '{}' } })), { 'move_file', ID, true })
  local t = setup()
  H.eq(t.e.Remap.status().why, 'starting')
  t.e.Bridge.inventory.moved = function() return 'restart' end
  H.eq(status(t), { 'move_again', nil, false })
  t = setup()
  t.e.DB.movesDone = function() error('no database') end
  t.run()
  t.e.DB.movesDone = function() return {} end
  H.eq(t.e.Remap.status().why, 'move_failed')
end)

H.test('move: the records of the pieces move with them', function()
  local t = setup({ rows = { purefx_made = { { uid = 'a', stamp = 's1', piece = J.encode(item('m', 'top', 'purefx_m1', 5)) }, { uid = 'b', stamp = 's2', piece = J.encode(item('m', 'top', 'purefx_m1', 9)) } } } })
  H.ok(t.run())
  local r = t.rows('purefx_made')
  H.eq({ J.decode(r[1].piece).coll, J.decode(r[1].piece).li, r[1].stamp, J.decode(r[2].piece).li }, { 'purefx_m6', 15, 's1', 9 })
end)

local function later(over)
  local rows = {
    purefx_uniforms = { { id = 1, job = 'police', model = 'm', pieces = J.encode({ ['11'] = { 'purefx_m1', 5, 1 }, p0 = { '', -1, 0 } }) }, { id = 2, job = 'police', model = 'f', pieces = J.encode({ ['11'] = { 'purefx_m1', 5, 1 } }) } },
    player_outfits = { { id = 4, model = 'mp_m_freemode_01', components = J.encode({ { component_id = 4, drawable = 9, texture = 2, slot = 'pants', collection = 'purefx_m2', ['local'] = 0 },
      { component_id = 9, drawable = 0, texture = 0, slot = 'vest' }, { component_id = 11, drawable = 300, texture = 1, slot = 'top', collection = 'purefx_m1', ['local'] = 5 } }),
      props = J.encode({ { prop_id = 0, drawable = 7, texture = 0, slot = 'hat', collection = 'Purefx_m1', ['local'] = 7 }, { prop_id = 1, drawable = -1, texture = 0, slot = 'glasses' } }) },
      { id = 5, model = 'mp_m_freemode_01', components = J.encode({ { component_id = 11, drawable = 5, texture = 0 } }) } },
    purefx_grants = { { char_id = 'A', model = 'm', given = 0, worn = J.encode({ { cat = 'tops', slot = 'top', coll = 'purefx_m1', li = 5, tex = 0 } }), pieces = J.encode({ { cat = 'hats', slot = 'hat', coll = 'purefx_m1', li = 7, tex = 0 } }) },
      { char_id = 'B', model = 'm', given = 1, worn = J.encode({ { cat = 'tops', slot = 'top', coll = 'purefx_m1', li = 5, tex = 0 } }), pieces = '[]' } },
  }
  for k, v in pairs(over or {}) do rows[k] = v end
  return rows
end

H.test('move: job uniforms, personal outfits and waiting old clothes', function()
  local before = later()
  local t = setup({ rows = later() })
  H.ok(t.run())
  local u, o, g = t.rows('purefx_uniforms'), t.rows('player_outfits'), t.rows('purefx_grants')
  H.eq(J.decode(u[1].pieces), { ['11'] = { 'purefx_m6', 15, 1 }, p0 = { '', -1, 0 } })
  H.eq(u[2].pieces, before.purefx_uniforms[2].pieces)
  local c, p = J.decode(o[1].components), J.decode(o[1].props)
  H.eq({ c[1].collection, c[1]['local'], c[1].texture, c[2].collection, c[3].collection, c[3]['local'], c[3].drawable }, { 'purefx_m2', 3, 2, nil, 'purefx_m6', 15, 300 })
  H.eq({ p[1].collection, p[1]['local'], p[2] }, { 'purefx_m9', 8, { prop_id = 1, drawable = -1, texture = 0, slot = 'glasses' } })
  H.eq({ o[2].components, o[2].props }, { before.player_outfits[2].components })
  local w, h = J.decode(g[1].worn)[1], J.decode(g[1].pieces)[1]
  H.eq({ w.cat, w.slot, w.coll, w.li, h.cat, h.coll, h.li }, { 'tops', 'top', 'purefx_m6', 15, 'hats', 'purefx_m9', 8 })
  H.eq(g[2].worn, before.purefx_grants[2].worn)
  local saved = {}
  for _, r in ipairs(t.rows('purefx_backup')) do saved[r.tbl .. '.' .. r.col] = r.old end
  H.eq({ saved['purefx_uniforms.pieces'], saved['player_outfits.components'], saved['player_outfits.props'], saved['purefx_grants.worn'] },
    { before.purefx_uniforms[1].pieces, before.player_outfits[1].components, before.player_outfits[1].props, before.purefx_grants[1].worn })
  H.no(t.said():find('Nothing tells which', 1, true))
end)

H.test('move: job uniforms, personal outfits and waiting old clothes move once', function()
  local t = setup({ moves = SWAP, rows = {
    purefx_uniforms = { { id = 1, model = 'm', pieces = J.encode({ ['11'] = { 'a', 1, 0 } }) } },
    player_outfits = { { id = 1, model = 'mp_m_freemode_01', components = J.encode({ { component_id = 11, slot = 'top', collection = 'a', ['local'] = 1 } }), props = '[]' } },
    purefx_grants = { { char_id = 'A', model = 'm', given = 0, worn = J.encode({ { cat = 'tops', slot = 'top', coll = 'a', li = 1, tex = 0 } }), pieces = '[]' } },
  } })
  for _ = 1, 3 do H.ok(t.run()) end
  H.eq({ J.decode(t.rows('purefx_uniforms')[1].pieces)['11'][2], J.decode(t.rows('player_outfits')[1].components)[1]['local'], J.decode(t.rows('purefx_grants')[1].worn)[1].li }, { 2, 2, 2 })
  H.no(t.said():find('Nothing tells which', 1, true))
end)

H.test('move: outfits from before a file that already ran are named once and left alone', function()
  local before = later()
  local t = setup({ rows = later({ purefx_moves = { { id = ID } } }) })
  H.ok(t.run())
  local _, times = t.said():gsub('Nothing tells which', '')
  H.eq(times, 1)
  H.ok(t.said():find(ID, 1, true))
  H.ok(t.run())
  _, times = t.said():gsub('Nothing tells which', '')
  H.eq(times, 1)
  H.eq({ t.rows('purefx_uniforms')[1].pieces, t.rows('player_outfits')[1].components, t.rows('purefx_grants')[1].worn },
    { before.purefx_uniforms[1].pieces, before.player_outfits[1].components, before.purefx_grants[1].worn })
  t = setup({ rows = { purefx_moves = { { id = ID } } } })
  H.ok(t.run())
  H.eq(t.said(), '')
end)

H.test('slot: a personal outfit wears the piece in the new slot, unless that one has a piece', function()
  local function outfit(vest)
    local t = slotSetup({ COAT }, { player_outfits = { { id = 8, model = 'mp_m_freemode_01', props = '[]', components = J.encode({ { component_id = 9, texture = 0, slot = 'vest', collection = vest, ['local'] = vest and 3 },
      { component_id = 11, texture = 1, slot = 'top', collection = 'purefx_m1', ['local'] = 6 } }) } } })
    H.ok(t.run())
    t.e.Worn, t.e.Rooms = {}, {}
    t.e.Bridge.onReady = function() end
    t.e.load('server/outfits.lua')
    return t.e.Outfits.wanted({ components = J.decode(t.rows('player_outfits')[1].components), props = {} }, 'm'), t.said()
  end
  H.eq(outfit(), { vest = { 'purefx_m1', 0, 1 } })
  local got, said = outfit('q')
  H.eq(got, { vest = { 'q', 3, 0 } })
  H.ok(said:find('personal 8', 1, true))
end)

H.test('slot: waiting old clothes get the kind of their new slot', function()
  local t = slotSetup({ COAT }, { purefx_grants = { { char_id = 'A', model = 'm', given = 0, worn = J.encode({ { cat = 'tops', slot = 'top', coll = 'purefx_m1', li = 6, tex = 1 } }), pieces = '[]' } } })
  H.ok(t.run())
  local p = t.e.Pieces.clean('m', J.decode(t.rows('purefx_grants')[1].worn)[1])
  H.eq({ p.slot, p.coll, p.li, p.tex }, { 'vest', 'purefx_m1', 0, 1 })
end)

H.test('move: a personal outfit that no longer fits its table is named and left alone', function()
  local long = {}
  for i = 1, 12 do long[i] = { component_id = 11, drawable = 4000, texture = 0, slot = 'top', collection = 'purefx_m1', ['local'] = 5, pad = ('x'):rep(12) } end
  local text = J.encode(long)
  H.ok(#text <= 1500 and #text > 1380)
  local t = setup({ moves = { { g = 'm', slot = 11, from = { 'purefx_m1', 5 }, to = { 'purefx_with_a_long_name', 15 } } }, rows = { player_outfits = { { id = 3, model = 'mp_m_freemode_01', components = text, props = '[]' } } } })
  H.ok(t.run())
  H.eq(t.rows('player_outfits')[1].components, text)
  H.ok(t.said():find('player_outfits 3 is too long', 1, true))
end)
