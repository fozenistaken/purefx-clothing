local H = require('harness')
local F = require('fakes')
local json = require('json')

local FILES = {
  ['data/script_data.json'] = '{"pieces":{"m:pack_m1:11:8":{"job":"police"},"m:pack_m1:11:9":{"price":40},"m:pack_m1:11:6":{"hidden":true}}}',
}
FILES['data/items_m.json'] = '{"pieces":[{"key":"m:pack_m1:11:40","hidden":true,"aliasOf":"x","aliasKey":"m:pack_m1:11:8"}]}'
for _, f in ipairs({ 'match_m', 'match_f', 'gloves_m', 'gear_m', 'handless_m', 'items' }) do FILES['data/' .. f .. '.json'] = '{}' end

local function setup(opts)
  opts = opts or {}
  local pos = H.vec(0, 0, 0)
  local e = H.new({ files = FILES, resources = opts.resources, exports = opts.exports,
    globals = { GetPlayerPed = function(s) return s end, GetEntityModel = function() return H.joaat('mp_m_freemode_01') end, GetEntityCoords = function() return pos end } })
  e.load('config.lua')
  e.Config.Stores = { { coords = H.vec(0, 0, 0), radius = 3.0 } }
  if opts.config then opts.config(e.Config) end
  e.load('shared/locale.lua')
  e.load('shared/pieces.lua')
  e.load('shared/live.lua')
  e.load('server/guard.lua')
  local t = { e = e, db = F.db(e), inv = F.inventory(e, opts), fw = F.framework(e), ui = F.ui(e) }
  e.Bridge = { framework = t.fw.impl, inventory = t.inv.impl, ui = t.ui.impl, onReady = function(fn) fn() end }
  for _, f in ipairs({ 'live', 'records', 'worn', 'prices', 'store', 'admin', 'starter', 'api' }) do e.load('server/' .. f .. '.lua') end
  function t.move(x) pos = H.vec(x, 0, 0) end
  function t.login(src)
    for _, fn in ipairs(t.fw.loaded) do e.spawn(fn, src, t.fw.chars[src]) end
    e.advance(2000)
  end
  function t.worn(char)
    local out = {}
    for uid, r in pairs(t.db.worn) do if r.char == char and r.slot then out[r.slot] = r.piece.li end end
    return out
  end
  t.fw.money[1] = { cash = 1000, bank = 500 }
  t.login(1)
  return t
end

local function top(li, over)
  local p = { cat = 'tops', coll = 'pack_m1', li = li or 1, tex = 0, price = 1 }
  for k, v in pairs(over or {}) do p[k] = v end
  return p
end
local function hat(li) return { cat = 'hats', coll = 'pack_m1', li = li or 1, tex = 0 } end

H.test('buying charges the server price and gives the pieces', function()
  local t = setup()
  local ok, total = t.ui.call('buy', 1, { top(9), hat() }, 'cash', false)
  H.ok(ok)
  H.eq(total, 140)
  H.eq(t.fw.money[1].cash, 860)
  H.eq(#t.inv.uids(1), 2)
end)

H.test('every bought piece has its own uid', function()
  local t = setup()
  t.ui.call('buy', 1, { top(1), top(1) }, 'cash', false)
  local u = t.inv.uids(1)
  H.eq(#u, 2)
  H.no(u[1] == u[2])
end)

H.test('wear now puts them on', function()
  local t = setup()
  H.ok(t.ui.call('buy', 1, { top(3), hat(2) }, 'bank', true))
  H.eq(t.worn('A'), { top = 3, hat = 2 })
  H.eq(t.fw.money[1].bank, 300)
end)

H.test('what must be refused is refused and costs nothing', function()
  local t = setup()
  local many = {}
  for i = 1, 31 do many[i] = top(i) end
  local cases = {
    { { {}, 'cash' }, 'basket' }, { { many, 'cash' }, 'basket' }, { { 'x', 'cash' }, 'basket' }, { { nil, 'cash' }, 'basket' },
    { { { top(6) }, 'cash' }, 'basket' }, { { { top(8) }, 'cash' }, 'basket' }, { { { top(1), 5 }, 'cash' }, 'basket' },
    { { { top(1) }, 'crypto' }, 'money' }, { { { top(1) }, nil }, 'money' }, { { { top(1) }, {} }, 'money' },
  }
  for i, c in ipairs(cases) do
    local ok, why = t.ui.call('buy', 1, c[1][1], c[1][2], false)
    H.no(ok, 'case ' .. i)
    H.eq(why, c[2], 'case ' .. i)
  end
  t.move(50)
  H.eq({ t.ui.call('buy', 1, { top(1) }, 'cash', false) }, { false, 'far' })
  H.eq(t.fw.money[1], { cash = 1000, bank = 500 })
  H.eq(#t.fw.charges, 0)
end)

H.test('the old place of a moved piece is not sold, it would become the new piece when it is worn', function()
  local t = setup()
  H.eq({ t.ui.call('buy', 1, { top(40) }, 'cash', false) }, { false, 'basket' })
  t.e.Store.grant(1)
  H.eq({ t.ui.call('buy', 1, { top(40) }, 'cash', false, true) }, { false, 'basket' })
  t.e.Config.Starter = { enabled = true, required = {} }
  H.eq({ t.ui.call('starter', 1, { top(40) }) }, { false, 'basket' })
  H.eq({ t.fw.money[1].cash, #t.inv.uids(1), next(t.db.worn) }, { 1000, 0 })
  t.e.Audit = { person = function() end, add = function() end }
  local r = t.e.spawn(t.e.ownExports.give, 1, { g = 'm', cat = 'tops', coll = 'pack_m1', li = 40 }, false)
  H.eq({ r.values[1] ~= false, #t.inv.uids(1) }, { true, 1 })
end)

H.test('a basket that is not a list is refused', function()
  local t = setup()
  H.no(t.ui.call('buy', 1, { a = top(1) }, 'cash', false))
  H.no(t.ui.call('buy', 1, setmetatable({}, { __len = function() return 1 end }), 'cash', false))
end)

H.test('not enough money', function()
  local t = setup()
  t.fw.money[1].cash = 10
  H.eq({ t.ui.call('buy', 1, { top(1) }, 'cash', false) }, { false, 'money' })
  H.eq(#t.inv.uids(1), 0)
end)

H.test('no room is refused before paying', function()
  local t = setup({ size = 1 })
  H.eq({ t.ui.call('buy', 1, { top(1), hat() }, 'cash', false) }, { false, 'full' })
  H.eq(#t.fw.charges, 0)
end)

H.test('a piece that cannot be given is refunded', function()
  local t = setup()
  t.inv.fail.add = true
  local ok, why = t.ui.call('buy', 1, { top(9) }, 'cash', false)
  H.no(ok)
  H.eq(why, 'full')
  H.eq(t.fw.money[1].cash, 1000)
end)

H.test('wear now: only the piece that found no place is refunded', function()
  local t = setup({ size = 0 })
  local ok, total = t.ui.call('buy', 1, { top(1), top(9) }, 'cash', true)
  H.ok(ok)
  H.eq(total, 100)
  H.eq(t.worn('A'), { top = 1 })
  H.eq(t.fw.money[1].cash, 900)
end)

H.test('the player leaves while the charge waits: what was paid for waits for the next login', function()
  local t = setup()
  t.fw.chargeWait = 300
  local r = t.e.spawn(t.ui.calls.buy, 1, { top(1) }, 'cash', false)
  t.e.advance(100)
  t.fw.chars[1] = 'C'
  t.e.advance(5000)
  H.ok(r.values[1])
  H.eq({ t.fw.money[1].cash, t.fw.refunds }, { 900, 0 })
  H.eq(#t.inv.uids(1), 0)
  t.fw.chars[1] = 'A'
  t.login(1)
  H.eq(t.worn('A'), { top = 1 })
end)

H.test('a character switch between two pieces: the second waits for its owner', function()
  local t = setup({ wait = 100 })
  local r = t.e.spawn(t.ui.calls.buy, 1, { top(1), hat() }, 'cash', false)
  t.e.advance(50)
  t.fw.chars[1] = 'C'
  t.e.advance(5000)
  H.ok(r.values[1])
  H.eq(#t.inv.uids(1), 1)
  H.eq({ t.fw.money[1].cash, t.fw.refunds }, { 800, 0 })
  t.fw.chars[1] = 'A'
  t.login(1)
  H.eq(t.worn('A'), { hat = 1 })
end)

H.test('leaving in the middle of a purchase gives no money back, and no piece is lost or doubled', function()
  for _, at in ipairs({ 40, 120, 220, 410, 900 }) do
    local t = setup({ wait = 50 })
    t.fw.money[1].cash = 5000
    local list = {}
    for i = 1, 12 do list[i] = top(20 + i) end
    t.e.spawn(t.ui.calls.buy, 1, list, 'cash', true)
    t.e.advance(at)
    t.fw.chars[1], t.inv.gone = nil, true
    for _, fn in ipairs(t.fw.unloaded) do t.e.spawn(fn, 1, 'A') end
    t.e.advance(5000)
    H.eq({ t.fw.money[1].cash, t.fw.refunds }, { 3800, 0 }, 'left after ' .. at)
    local seen, n = {}, 0
    for _, p in pairs(t.inv.bag[1] or {}) do seen[p.li] = (seen[p.li] or 0) + 1 end
    for _, r in pairs(t.db.worn) do seen[r.piece.li] = (seen[r.piece.li] or 0) + 1 end
    for _, times in pairs(seen) do
      n = n + 1
      H.eq(times, 1, 'left after ' .. at)
    end
    H.eq(n, 12, 'left after ' .. at)
  end
end)

H.test('a piece without room is refunded only while its buyer is still here', function()
  local t = setup({ size = 0, wait = 50 })
  t.fw.money[1].cash = 5000
  t.e.spawn(t.ui.calls.buy, 1, { top(1), top(2), hat(3) }, 'cash', true)
  t.e.advance(60)
  t.fw.chars[1] = nil
  for _, fn in ipairs(t.fw.unloaded) do t.e.spawn(fn, 1, 'A') end
  t.e.advance(5000)
  H.eq({ t.fw.money[1].cash, t.fw.refunds }, { 4700, 0 })
  local n = 0
  for _ in pairs(t.db.worn) do n = n + 1 end
  H.eq(n, 3)
end)

H.test('an account the server owner did not allow is refused', function()
  local t = setup()
  t.fw.money[1].crypto = 5000
  H.eq({ t.ui.call('buy', 1, { top(1) }, 'crypto', false) }, { false, 'money' })
  H.eq(t.fw.money[1].crypto, 5000)
end)

H.test('two purchases at once: one is busy', function()
  local t = setup()
  t.fw.chargeWait = 300
  local a = t.e.spawn(t.ui.calls.buy, 1, { top(1) }, 'cash', false)
  local b = t.e.spawn(t.ui.calls.buy, 1, { top(1) }, 'cash', false)
  t.e.advance(5000)
  H.ok(a.values[1])
  H.eq({ b.values[1], b.values[2] }, { false, 'busy' })
  H.eq(#t.fw.charges, 1)
end)

H.test('a free basket never charges', function()
  local t = setup()
  t.db.prices['cat|m|tops'] = 0
  t.ui.call('setPrices', 1, {}, nil)
  t.fw.admins[1] = true
  t.ui.call('setPrices', 1, { 'cat|m|tops' }, 0)
  t.fw.money[1].cash = 0
  H.ok(t.ui.call('buy', 1, { top(1) }, 'cash', false))
  H.eq(#t.fw.charges, 0)
end)

H.test('the price names the resource as the reason', function()
  local t = setup()
  t.ui.call('buy', 1, { top(1) }, 'cash', false)
  H.eq(t.fw.charges[1].reason, 'purefx_wardrobe')
end)

H.test('a gift needs a grant that has not run out', function()
  local t = setup()
  t.move(50)
  H.eq({ t.ui.call('buy', 1, { top(1) }, 'cash', false, true) }, { false, 'far' })
  t.fw.admins[1] = true
  t.ui.commands.clothingmenu.fn(1, {})
  H.eq(t.e.sentTo('purefx_wardrobe:adminOpen')[1].src, 1)
  H.ok(t.ui.call('buy', 1, { top(1) }, 'cash', false, true))
  H.eq(#t.fw.charges, 0)
  t.e.advance(31 * 60 * 1000)
  H.no(t.ui.call('buy', 1, { top(1) }, 'cash', false, true))
end)

H.test('a gift grant ends when the menu closes or the player leaves', function()
  local t = setup()
  t.move(50)
  t.fw.admins[1] = true
  t.ui.commands.clothingmenu.fn(1, {})
  t.ui.call('giftDone', 1)
  H.no(t.ui.call('buy', 1, { top(1) }, 'cash', false, true))
  t.ui.commands.clothingmenu.fn(1, {})
  for _, fn in ipairs(t.fw.unloaded) do fn(1, 'A') end
  H.no(t.ui.call('buy', 1, { top(1) }, 'cash', false, true))
end)

H.test('the admin command: rights, target, console', function()
  local t = setup()
  t.ui.commands.clothingmenu.fn(1, {})
  H.eq(#t.e.sentTo('purefx_wardrobe:adminOpen'), 0)
  t.fw.admins[1] = true
  t.ui.commands.clothingmenu.fn(1, { id = 99 })
  H.eq(t.ui.notices[#t.ui.notices].key, 'player_not_found')
  t.ui.commands.clothingmenu.fn(1, { id = 2 })
  H.eq(t.e.sentTo('purefx_wardrobe:adminOpen')[1].src, 2)
  t.ui.commands.clothingmenu.fn(0, {})
  t.ui.commands.clothingmenu.fn(0, { id = 2 })
  H.eq(#t.e.sentTo('purefx_wardrobe:adminOpen'), 2)
end)

H.test('the admin id can come from another resource', function()
  local t = setup({ resources = { my_ids = 'started' }, exports = { my_ids = { Resolve = function(n) return n == 777 and 2 or nil end } },
    config = function(c) c.AdminMenu.resolve = { resource = 'my_ids', export = 'Resolve' } end })
  t.fw.admins[1] = true
  t.ui.commands.clothingmenu.fn(1, { id = 777 })
  H.eq(t.e.sentTo('purefx_wardrobe:adminOpen')[1].src, 2)
  t.ui.commands.clothingmenu.fn(1, { id = 2 })
  H.eq(#t.e.sentTo('purefx_wardrobe:adminOpen'), 1)
end)

H.test('prices: only admins, checked keys, 10000 at most, nil removes', function()
  local t = setup()
  H.no(t.ui.call('setPrices', 1, { 'm|pack_m1|jbib|1' }, 5))
  t.fw.admins[1] = true
  H.ok(t.ui.call('setPrices', 1, { 'm|pack_m1|jbib|1', 'bad key', 7, {} }, 5))
  H.eq(json.encode(t.db.prices), '{"m|pack_m1|jbib|1":5}')
  for _, p in ipairs({ -1, 1.5, 10000001, '5', {}, 0 / 0, 1 / 0 }) do H.no(t.ui.call('setPrices', 1, { 'm|pack_m1|jbib|1' }, p), tostring(p)) end
  local many = {}
  for i = 1, 10001 do many[i] = 'm|pack_m1|jbib|1' end
  H.no(t.ui.call('setPrices', 1, many, 5))
  H.no(t.ui.call('setPrices', 1, 'x', 5))
  H.ok(t.ui.call('setPrices', 1, { 'm|pack_m1|jbib|1' }, nil))
  H.eq(next(t.db.prices), nil)
end)

H.test('the price list says who is an admin and carries the app prices', function()
  local t = setup()
  local p = t.ui.call('prices', 1)
  H.eq(p.admin, false)
  H.eq(p.default, 100)
  H.eq(p.list['m|pack_m1|jbib|9'], 40)
end)

H.test('the price export keeps its name and arguments', function()
  H.eq((setup()).e.ownExports.priceOf('m', 'tops', 'pack_m1', 9, 0), 40)
end)

local function outfit() return { top(1), { cat = 'legs', coll = '', li = 2, tex = 0 }, { cat = 'shoes', coll = '', li = 3, tex = 0 } } end

H.test('first outfit: free, once, worn', function()
  local t = setup()
  H.ok(t.ui.call('starterNeeded', 1))
  H.ok(t.ui.call('starter', 1, outfit()))
  H.eq(t.worn('A'), { top = 1, pants = 2, shoes = 3 })
  H.eq(#t.fw.charges, 0)
  H.no(t.ui.call('starterNeeded', 1))
  H.eq({ t.ui.call('starter', 1, outfit()) }, { false, 'done' })
end)

H.test('first outfit: two calls at once give it once', function()
  local t = setup({ wait = 50 })
  local a = t.e.spawn(t.ui.calls.starter, 1, outfit())
  local b = t.e.spawn(t.ui.calls.starter, 1, outfit())
  t.e.advance(5000)
  H.ok(a.values[1])
  H.no(b.values[1])
  local n = 0
  for _ in pairs(t.db.worn) do n = n + 1 end
  H.eq(n, 3)
end)

H.test('first outfit: what is wrong is refused', function()
  local t = setup()
  local function try(list) return { t.ui.call('starter', 1, list) } end
  H.eq(try({ top(1) }), { false, 'missing' })
  local two = outfit()
  two[4] = top(5)
  H.eq(try(two), { false, 'basket' })
  H.eq(try({}), { false, 'basket' })
  H.eq(try('x'), { false, 'basket' })
  local job = outfit()
  job[1] = top(8)
  H.eq(try(job), { false, 'basket' })
  local many = {}
  for i = 1, 20 do many[i] = top(i) end
  H.eq(try(many), { false, 'basket' })
  H.eq(t.worn('A'), {})
  H.ok(t.ui.call('starterNeeded', 1))
end)

H.test('first outfit: gloves and a badge share a place', function()
  FILES['data/gloves_m.json'] = '[{"c":"pack_m3","l":2}]'
  local t = setup()
  local list = outfit()
  list[4] = { cat = 'gloves', coll = 'pack_m3', li = 2, tex = 0 }
  list[5] = { cat = 'decals', coll = 'pack_m3', li = 3, tex = 0 }
  H.eq({ t.ui.call('starter', 1, list) }, { false, 'basket' })
  list[5] = nil
  H.ok(t.ui.call('starter', 1, list))
  FILES['data/gloves_m.json'] = '{}'
end)

H.test('first outfit: a character with clothes is done', function()
  local t = setup()
  t.ui.call('buy', 1, { top(1) }, 'cash', false)
  H.no(t.ui.call('starterNeeded', 1))
  H.eq({ t.ui.call('starter', 1, outfit()) }, { false, 'done' })
  H.ok(t.db.starter.A.given)
end)

H.test('first outfit: an inventory that has not loaded decides nothing', function()
  local t = setup()
  t.inv.loaded = false
  H.no(t.ui.call('starterNeeded', 1))
  H.eq(t.db.starter.A, nil)
end)

H.test('first outfit: given at the next login when it could not be given now', function()
  local t = setup()
  t.db.starter.A = { outfit = { { g = 'm', slot = 'top', coll = 'pack_m1', li = 4, tex = 0, label = 'x', description = 'y' } }, given = false }
  t.login(1)
  H.eq(t.worn('A'), { top = 4 })
  H.ok(t.db.starter.A.given)
  t.login(1)
  local n = 0
  for _ in pairs(t.db.worn) do n = n + 1 end
  H.eq(n, 1)
end)

H.test('first outfit: a second piece for one slot goes to the inventory, or waits while that is full', function()
  local function vest(li) return { g = 'm', slot = 'vest', coll = 'pack_m1', li = li, tex = 0, label = 'x', description = 'y' } end
  local t = setup()
  t.db.starter.A = { outfit = { vest(1), vest(2) }, given = false }
  t.login(1)
  H.eq({ t.worn('A'), #t.inv.uids(1) }, { { vest = 2 }, 1 })
  t = setup({ size = 0 })
  t.db.starter.A = { outfit = { vest(1), vest(2) }, given = false }
  t.login(1)
  H.eq({ t.worn('A'), #t.inv.uids(1) }, { { vest = 1 }, 0 })
  t.inv.size = 5
  t.login(1)
  H.eq({ t.worn('A'), #t.inv.uids(1) }, { { vest = 1 }, 1 })
end)

H.test('first outfit: switched off', function()
  local t = setup({ config = function(c) c.Starter.enabled = false end })
  H.no(t.ui.call('starterNeeded', 1))
  H.no(t.ui.call('starter', 1, outfit()))
end)

H.test('every store call has a rate', function()
  local t = setup()
  for name, o in pairs(t.ui.opts) do H.ok(o.rate and o.rate >= 100, name) end
end)

local GAME = '{"pieces":{"m:base:11:8":{"job":"police"},"m:base:11:6":{"hidden":true},"m:base:11:7":{"notForSale":true},"m:base:11:9":{"price":500}}}'

local function gameSetup()
  local plain = FILES['data/script_data.json']
  FILES['data/script_data.json'] = GAME
  local t = setup()
  t.ui.call('prices', 1)
  t.e.Pieces.listPrices('m')
  FILES['data/script_data.json'] = plain
  return t
end

H.test("the game's own pieces keep their rules under the name base", function()
  for _, name in ipairs({ 'base', 'BASE', 'Base' }) do
    for _, li in ipairs({ 6, 7, 8 }) do
      H.eq({ gameSetup().ui.call('buy', 1, { top(li, { coll = name }) }, 'cash', false) }, { false, 'basket' }, name .. li)
    end
    local t = gameSetup()
    H.eq({ t.ui.call('buy', 1, { top(9, { coll = name }) }, 'cash', false) }, { true, 500 }, name)
    H.eq(t.inv.bag[1][1].coll, '')
    local list = outfit()
    list[1] = top(8, { coll = name })
    H.eq({ gameSetup().ui.call('starter', 1, list) }, { false, 'basket' }, name)
  end
end)

H.test('a piece named by category finds the rules of the game too', function()
  local e = gameSetup().e
  H.eq(e.Pieces.ref({ g = 'm', cat = 'tops', coll = 'base', li = 9 }).coll, '')
  H.eq(e.ownExports.priceOf('m', 'tops', '', 9, 0), 500)
end)

H.test('first outfit: what another login is already giving is not given again', function()
  local t = setup()
  t.db.starter.A = { outfit = { { g = 'm', slot = 'top', coll = 'pack_m1', li = 4, tex = 0, label = 'x', description = 'y' } }, given = false }
  local mark = t.e.DB.starterGiven
  t.e.DB.starterGiven = function(...)
    t.e.Wait(100)
    return mark(...)
  end
  local give = t.fw.loaded[#t.fw.loaded]
  t.e.spawn(give, 1, 'A')
  t.e.Guard.drop(1)
  t.e.spawn(give, 1, 'A')
  t.e.advance(2000)
  local n = 0
  for _ in pairs(t.db.worn) do n = n + 1 end
  H.eq(n + #t.inv.uids(1), 1)
end)

H.test('the price list may be asked for once a second', function()
  H.eq(setup().ui.opts.prices.rate, 1000)
end)

H.test('record: everything that is made is on record: bought, given, first outfit, gift', function()
  local t = setup({ sealed = false })
  local function allReal()
    local n = 0
    for _, p in pairs(t.inv.bag[1] or {}) do
      n = n + 1
      H.ok(t.db.made[p.uid] and t.db.made[p.uid].stamp == p.stamp and #p.stamp == 16, p.uid)
    end
    for uid, r in pairs(t.db.worn) do
      n = n + (r.slot and 1 or 0)
      H.ok(t.db.made[uid], uid)
    end
    return n
  end
  H.ok(t.ui.call('starter', 1, outfit()))
  H.ok(t.ui.call('buy', 1, { top(1), hat() }, 'cash', false))
  H.ok(t.ui.call('buy', 1, { top(2) }, 'cash', true))
  t.fw.admins[1] = true
  t.ui.commands.clothingmenu.fn(1, {})
  H.ok(t.ui.call('buy', 1, { top(3) }, 'cash', false, true))
  t.e.spawn(t.e.ownExports.give, 1, { g = 'm', cat = 'tops', coll = 'pack_m1', li = 4, tex = 0 })
  t.e.advance(2000)
  H.eq(allReal(), 8)
  for slot in pairs(t.inv.bag[1]) do H.ok((t.ui.call('wear', 1, slot))) break end
end)

H.test('record: without a record nothing is sold and the money goes back', function()
  local t = setup()
  t.db.fail.madeAdd = true
  H.eq({ t.ui.call('buy', 1, { top(1), hat() }, 'cash', false) }, { false, 'failed' })
  H.eq({ t.fw.money[1].cash, #t.inv.uids(1), next(t.db.made) }, { 1000, 0 })
end)

H.test('record: a piece that found no room leaves no record', function()
  local t = setup({ size = 0 })
  H.ok(t.ui.call('buy', 1, { top(1), top(9) }, 'cash', true))
  local n = 0
  for _ in pairs(t.db.made) do n = n + 1 end
  H.eq(n, 1)
end)

H.test('record: a first outfit that could not be put on record waits for the next login', function()
  local t = setup({ sealed = false })
  t.db.fail.madeAdd = 1
  H.ok(t.ui.call('starter', 1, outfit()))
  H.eq(t.worn('A'), {})
  t.login(1)
  H.eq(t.worn('A'), { top = 1, pants = 2, shoes = 3 })
end)
