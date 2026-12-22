local H = require('harness')

local function env(rows)
  local log = {}
  local function answer(kind)
    local function ask(q, v)
      log[#log + 1] = { kind = kind, q = q, v = v or {} }
      local _, marks = q:gsub('%?', '')
      if #(v or {}) ~= marks then error(('%d values for %d marks: %s'):format(#(v or {}), marks, q), 2) end
      local r = rows and rows[kind]
      if type(r) == 'function' then return r(q, v) end
      return r
    end
    return setmetatable({ await = ask }, { __call = function(_, ...) return ask(...) end })
  end
  local e = H.new({ globals = { MySQL = { query = answer('query'), update = answer('update'), insert = answer('insert'), single = answer('single'),
    transaction = { await = function(list)
      log[#log + 1] = { kind = 'transaction', list = list }
      for _, x in ipairs(list) do
        local _, marks = x.query:gsub('%?', '')
        if #x.values ~= marks then error(('%d values for %d marks: %s'):format(#x.values, marks, x.query), 2) end
      end
      return rows == nil or rows.transaction ~= false
    end } } } })
  e.Bridge = { framework = { ensureTable = function(name, sql) log[#log + 1] = { kind = 'table', name = name, q = sql } return true end } }
  e.load('server/db.lua')
  return e.DB, log, e
end

local P = { uid = 'u', stamp = 's', g = 'm', slot = 'top', coll = 'c', li = 1, tex = 0 }

H.test('every query has as many values as marks', function()
  local DB = env({ update = 1, insert = 5, query = {}, single = nil })
  H.ok(DB.run({ DB.q.wornAdd('u', 'A', 'top', P), DB.q.wornFree('u'), DB.q.wornAway('u', 'A'), DB.q.wornDrop('u'), DB.q.wornPark('u', 'A', P),
    DB.q.ownedAdd('u', 'A', P) }))
  H.ok(DB.run(DB.retake('u', 'A', 'top', P)))
  H.ok(DB.run(DB.parkIn('u', 'A', P)))
  H.ok(DB.run(DB.wearFrom('u', 's', 'A', 'top', P)))
  H.ok(DB.run({ DB.q.madePut('u', 's', P), DB.q.madeDrop('u'), DB.q.madeAdd({ P, P, P }), DB.q.madeKeep({ P }), DB.q.importDone('qb-inventory') }))
  DB.made('u') DB.imported('qb-inventory')
  H.no(DB.ownedTake('u', 'A') == nil)
  DB.worn('A') DB.wornRow('u') DB.wornAwayDelete('A', {}) DB.wornAwayDelete('A', { 'u' }) DB.wornAwayDelete('A', { 'u', 'v', 'w' }) DB.wornAwayDeleteOne('u') DB.wornAwayDeleteMany({ 'u' }) DB.wornAwayDeleteMany({ 'u', 'v', 'w' }) DB.owned('A') DB.prices()
  DB.starter('A') DB.starterAdd('A', {}, true) DB.starterGiven('A')
  DB.outfits('A', 'police') DB.outfit(1) DB.outfitAdd('A', 'police', 'x', 'm', {}) DB.outfitUpdate(1, 'm', {}) DB.outfitRename(1, 'y') DB.outfitDelete(1)
  DB.setPrices({ 'a', 'b', 'c' }, 5)
  DB.setPrices({ 'a', 'b', 'c' }, nil)
  DB.live() DB.liveSet('piece', 'k', {}) DB.liveDrop('piece', 'k') DB.auditAdd('me', 'give', {}) DB.audit(nil, 5)
  H.ok(DB.run({ DB.q.liveDrop('piece', 'k'), DB.q.liveKeep('piece', 'k', '{}'), DB.q.livePut('piece', 'k', {}) }))
end)

H.test('the tables are made once each', function()
  local DB, log = env()
  DB.ensure()
  local names = {}
  for _, l in ipairs(log) do
    H.ok(l.q:find('CREATE TABLE IF NOT EXISTS `' .. l.name .. '`', 1, true), l.name)
    names[#names + 1] = l.name
  end
  H.eq(names, { 'purefx_worn', 'purefx_owned', 'purefx_made', 'purefx_outfits', 'purefx_uniforms', 'purefx_peds', 'purefx_grants', 'player_outfits', 'player_outfit_codes', 'purefx_prices', 'purefx_starter', 'purefx_moves', 'purefx_backup', 'purefx_live', 'purefx_drafts', 'purefx_audit' })
end)

H.test('a worn row gives its piece as a table and NULL as nil', function()
  local DB = env({ query = { { uid = 'u', slot = 'top', piece = '{"li":4}', parked = 0 }, { uid = 'v', piece = '{"li":5}', parked = 1 } } })
  local rows = DB.worn('A')
  H.eq({ rows[1].slot, rows[1].piece.li, rows[1].parked }, { 'top', 4, false })
  H.eq(rows[2].slot, nil)
  H.ok(rows[2].parked)
end)

H.test('a row that cannot be read is left out and named', function()
  local DB, _, e = env({ query = { { uid = 'u', slot = 'top', piece = '{', parked = 0 } } })
  H.eq(#DB.worn('A'), 0)
  H.ok(table.concat(e.printed):find('u'))
end)

H.test('a failed transaction is false, also when it raises an error', function()
  local DB = env({ transaction = false })
  H.no(DB.run({ DB.q.wornAway('u', 'A') }))
  local D2, _, e = env()
  e.MySQL.transaction.await = function() error('dead') end
  H.no(D2.run({ D2.q.wornAway('u', 'A') }))
end)

H.test('many prices are written in parts', function()
  local DB, log = env({ query = {} })
  local keys = {}
  for i = 1, 1200 do keys[i] = 'k' .. i end
  DB.setPrices(keys, 9)
  H.eq(#log, 3)
end)

H.test('a starter that exists is not added twice', function()
  H.no((env({ update = 0 })).starterAdd('A', {}, false))
  H.ok((env({ update = 1 })).starterAdd('A', {}, false))
end)

H.test('parking frees only a waiting row and never changes one that is worn', function()
  local DB = env()
  local list = DB.parkIn('u', 'A', P)
  H.ok(list[1].query:find('DELETE', 1, true) and list[1].query:find('`slot` IS NULL', 1, true))
  H.no(list[2].query:find('ON DUPLICATE', 1, true))
end)

H.test('a piece that comes off is no longer parked, and only its wearer can take it off', function()
  local q = (env()).q.wornAway('u', 'A')
  H.ok(q.query:find('`parked` = 0', 1, true) and q.query:find('`char_id` = ?', 1, true))
  H.eq(q.values, { 'u', 'A' })
end)

H.test('a first outfit is marked as given only once', function()
  H.ok((env({ update = 1 })).starterGiven('A'))
  H.no((env({ update = 0 })).starterGiven('A'))
end)
