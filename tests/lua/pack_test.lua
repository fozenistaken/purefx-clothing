local H = require('harness')
local F = require('fakes')
local W = require('pedworld')

local function near(a, b) return math.abs(a - b) < 0.02 end

local function client()
  local t = W.new({ files = { 'ped', 'match', 'motion', 'dress', 'camera', 'menu', 'screen', 'pack' }, data = { ['data/options.json'] = '{"inventory":"mat"}' } })
  local e = t.e
  e.FreezeEntityPosition = function(_, on) t.frozen = on end
  for _, n in ipairs({ 'IsPedInAnyVehicle', 'IsEntityDead', 'IsPedRagdoll', 'IsPedFalling', 'IsPedSwimming', 'IsPedClimbing' }) do e[n] = function() return t.off == n end end
  t.health = 200
  e.GetEntityHealth = function() return t.health end
  t.frames = {}
  local frame = e.Camera.frame
  e.Camera.frame = function(f, now)
    t.frames[#t.frames + 1] = f
    frame(f, now)
  end
  t.answer.pack = { name = 'Jordan Reyes', cash = 5, bank = 6, worn = {}, list = {} }
  t.answer.wardrobe = { worn = { hat = { 'x', 1, 0 } }, list = {} }
  e.callNui('ready')
  function t.nui(n, d)
    local out = {}
    e.spawn(e.nui[n], d or {}, function(x) out.v = x end)
    e.advance(1000)
    return out
  end
  return t, e
end

H.test('pack: opening gives the layout, the slots, the texts and the data, and shows the character', function()
  local t = client()
  local r = t.nui('packOpen').v
  H.eq({ r.ok, r.layout, r.ped, #r.slots, r.data.name, r.lang }, { true, 'mat', true, 14, 'Jordan Reyes', 'en' })
  H.eq(r.slots[9].key, 'top')
  H.ok(t.frozen)
end)

H.test('pack: in a car or down it opens without the character', function()
  local t = client()
  t.off = 'IsPedInAnyVehicle'
  local r = t.nui('packOpen').v
  H.eq({ r.ok, r.ped }, { true, false })
  H.no(t.frozen)
end)

H.test('pack: before a character is loaded it refuses', function()
  local t = client()
  t.isLoaded = false
  H.eq(t.nui('packOpen').v.ok, false)
end)

H.test('pack: the character stands where the page wants it', function()
  local t = client()
  t.nui('packOpen')
  t.nui('packFrame', { x = 0.3, y = 0.5, h = 0.8 })
  local f = t.frames[#t.frames]
  H.ok(near(f.tx, 0.3) and near(f.height, -0.06))
  local full = f.dist
  t.nui('packFrame', { x = 0.5, y = 0.6, h = 0.4 })
  f = t.frames[#t.frames]
  H.ok(near(f.dist, full * 2))
  H.ok(f.height > 0.2)
  local n = #t.frames
  for _, bad in ipairs({ {}, { x = 'a', y = 1, h = 1 }, { x = 0.5, y = 0.5, h = 0 }, { x = 0 / 0, y = 0.5, h = 0.5 } }) do t.nui('packFrame', bad) end
  H.eq(#t.frames, n)
end)

H.test('pack: the page cannot turn the character or the camera', function()
  local t, e = client()
  t.nui('packOpen')
  H.eq(e.nui.packCam, nil)
end)

H.test('pack: a change of clothes answers the waiting page with the new list', function()
  local t, e = client()
  t.nui('packOpen')
  local w = t.nui('packWait')
  H.eq(w.v, nil)
  e.fire('purefx_wardrobe:wornChanged', '', {})
  e.advance(500)
  H.ok(w.v.data.worn.hat)
end)

H.test('pack: a quiet wait is answered, so the page can ask again', function()
  local t, e = client()
  t.nui('packOpen')
  local w = t.nui('packWait')
  e.advance(30000)
  H.eq(w.v, {})
end)

H.test('pack: a hit takes the camera away and tells the page to close', function()
  local t, e = client()
  t.nui('packOpen')
  local w = t.nui('packWait')
  t.health = 150
  e.advance(1000)
  H.eq(w.v, { closed = true })
  H.eq(t.frozen, false)
end)

H.test('pack: closing frees the character and answers the waiting page', function()
  local t = client()
  t.nui('packOpen')
  local w = t.nui('packWait')
  t.nui('packClose')
  H.eq(w.v, { closed = true })
  H.eq(t.frozen, false)
end)

H.test('pack: a page that waits while closed is answered at once', function()
  local t = client()
  H.eq(t.nui('packWait').v, { closed = true })
end)

H.test('pack: wear, take off to a slot and all off go to the server and bring the new list', function()
  local t = client()
  t.nui('packOpen')
  local r = t.nui('packWear', { slot = 4 }).v
  H.eq({ r.ok, r.data.worn.hat ~= nil }, { true, true })
  t.nui('packTakeOff', { key = 'hat', slot = 7 })
  t.nui('packStrip')
  local got = {}
  for _, c in ipairs(t.sentCalls) do if c[1] == 'wear' or c[1] == 'takeOff' or c[1] == 'strip' then got[#got + 1] = c end end
  H.eq(got, { { 'wear', 4 }, { 'takeOff', 'hat', 7 }, { 'strip' } })
  t.answer.wear = false
  H.eq(t.nui('packWear', { slot = 4 }).v.ok, false)
end)

H.test('pack: giving uses the inventory, and only with whole values', function()
  local t, e = client()
  local got
  e.Bridge.inventory = { give = function(...) got = { ... } return true end }
  t.nui('packOpen')
  H.eq(t.nui('packGive', { id = 7, slot = 3, n = 2 }).v, { ok = true })
  H.eq(got, { 7, 3, 2 })
  got = nil
  for _, bad in ipairs({ {}, { id = 'x', slot = 3, n = 1 }, { id = 7, slot = {}, n = 1 }, { id = 7, slot = 3, n = 0 }, { id = 7, slot = 3, n = 1.5 } }) do
    H.eq(t.nui('packGive', bad).v, { ok = false })
  end
  H.eq(got, nil)
end)

H.test('pack: people are only asked for when this inventory can give', function()
  local t, e = client()
  t.answer.people = { { id = 2, name = 'Dee' } }
  t.nui('packOpen')
  e.Bridge.inventory = {}
  H.eq(t.nui('packPeople').v, { people = {} })
  e.Bridge.inventory = { give = function() return true end }
  H.eq(t.nui('packPeople').v, { people = { { id = 2, name = 'Dee' } }, })
end)

H.test('pack: the page can ask for the carried items where the inventory does not send them', function()
  local t, e = client()
  e.Bridge.inventory = { items = function() return { { name = 'bread', slot = 1 } } end }
  H.eq(t.nui('packItems').v.items, nil)
  t.nui('packOpen')
  H.eq(t.nui('packItems').v.items[1].name, 'bread')
end)

H.test('pack: the clothing menu closes when the inventory opens', function()
  local t, e = client()
  e.spawn(e.commands.clothes.fn)
  e.advance(50)
  H.ok(e.Screen.isOpen())
  t.nui('packOpen')
  H.no(e.Screen.isOpen())
end)

local function server(name, page)
  local e = H.new({ files = { ['web/build/index.html'] = page or false, ['html/index.html'] = page or false } })
  e.load('config.lua')
  e.load('shared/locale.lua')
  local t = { e = e, fw = F.framework(e), ui = F.ui(e), at = { [1] = H.vec(0, 0, 0), [2] = H.vec(2, 0, 0), [3] = H.vec(9, 0, 0), [4] = H.vec(1, 0, 0) }, bucket = {} }
  t.fw.chars = { [1] = 'A', [2] = 'B', [3] = 'C', [4] = 'D' }
  t.fw.impl.getName = function(src) return 'Name ' .. src end
  t.fw.money[1] = { cash = 12, bank = 34 }
  e.GetPlayerPed = function(s) return s end
  e.DoesEntityExist = function(p) return t.at[p] ~= nil end
  e.GetEntityCoords = function(p) return t.at[p] end
  e.GetPlayerRoutingBucket = function(s) return t.bucket[s] or 0 end
  e.Worn = { wardrobe = function() return { worn = { a = 1 }, list = { 1 } } end }
  e.Bridge = { names = { inventory = name or 'none' }, framework = t.fw.impl, ui = t.ui.impl, onReady = function(fn) fn() end }
  e.load('server/pack.lua')
  return t
end

H.test('pack server: an inventory page without our line is named in the console, with the line', function()
  local LINE = '<script src="https://cfx-nui-purefx_wardrobe/html/inventory/connect-ox.js"></script>'
  local said = table.concat(server('ox_inventory', '<head></head>').e.printed, '\n')
  H.ok(said:find(LINE, 1, true) and said:find('ox_inventory/web/build/index.html', 1, true))
  H.eq(#server('ox_inventory', '<head>' .. LINE .. '</head>').e.printed, 0)
  H.ok(table.concat(server('qb-inventory').e.printed, '\n'):find('connect-qb.js', 1, true))
  H.eq(#server('whip').e.printed, 0)
  H.eq(#server('none').e.printed, 0)
end)

H.test('pack server: the name, the money and the wardrobe', function()
  local t = server()
  local r = t.ui.call('pack', 1)
  H.eq({ r.name, r.cash, r.bank, r.worn.a, r.list[1] }, { 'Name 1', 12, 34, 1, 1 })
end)

H.test('pack server: only people within reach, in the same world, nearest first', function()
  local t = server()
  t.bucket[4] = 5
  local r = t.ui.call('people', 1)
  H.eq({ #r, r[1].id, r[1].name }, { 1, 2 })
  t.e.Config.GiveShows = 'name'
  H.eq(t.ui.call('people', 1)[1].name, 'Name 2')
  t.bucket[4] = 0
  r = t.ui.call('people', 1)
  H.eq({ #r, r[1].id, r[2].id }, { 2, 4, 2 })
  t.at[1] = nil
  H.eq(#t.ui.call('people', 1), 0)
end)

H.test('a piece outside the pockets list gets its picture and name from its own item data', function()
  local t, e = client()
  local piece = { uid = 'x', g = 'm', slot = 'top', coll = 'pack_m1', li = 3, tex = 0, image = true, label = 'Puffer' }
  local bare = { uid = 'y', g = 'm', slot = 'top', coll = 'pack_m1', li = 4, tex = 0 }
  local r = t.nui('packPics', { list = { e.json.encode(piece), e.json.encode(bare), '{"name":"bread"}', 'not json', 5 } }).v
  H.eq(r.pics[1].label, 'Puffer')
  H.ok(r.pics[1].img:find('/html/pics/m/pack_m1/', 1, true), r.pics[1].img)
  H.ok(r.pics[1].img:find('_003_a.webp', 1, true), r.pics[1].img)
  H.eq(r.pics[2].img, false)
  H.eq({ r.pics[3], r.pics[4], r.pics[5] }, { false, false, false })
  local many = {}
  for i = 1, 80 do many[i] = e.json.encode(piece) end
  H.eq(#t.nui('packPics', { list = many }).v.pics, 60)
end)
H.test('pack: closed before the server answered, the player keeps the camera and can walk', function()
  local t, e = client()
  t.callWait = 80
  local first, again = {}, {}
  e.spawn(e.nui.packOpen, {}, function(r) first.v = r end)
  e.advance(30)
  e.spawn(e.nui.packClose, {}, function() end)
  e.advance(5000)
  H.eq({ e.Pack.isShown(), t.frozen, first.v.ok }, { false, nil, false })
  e.spawn(e.nui.packOpen, {}, function() end)
  e.advance(10)
  e.spawn(e.nui.packClose, {}, function() end)
  e.spawn(e.nui.packOpen, {}, function(r) again.v = r end)
  e.advance(1000)
  H.eq({ e.Pack.isShown(), t.frozen, again.v.ok }, { true, true, true })
end)
