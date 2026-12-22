local H = require('harness')
local W = require('pedworld')

local function new(config, data)
  local t = W.new({ files = { 'ped', 'match', 'motion', 'dress', 'camera', 'menu', 'screen' }, config = config, data = data })
  local e = t.e
  t.frozen = nil
  e.FreezeEntityPosition = function(_, on) t.frozen = on end
  for _, n in ipairs({ 'IsPedInAnyVehicle', 'IsEntityDead', 'IsPedRagdoll', 'IsPedFalling', 'IsPedSwimming', 'IsPedClimbing' }) do e[n] = function() return t.off == n end end
  t.health = 200
  e.GetEntityHealth = function() return t.health end
  e.SetCamCoord = function(_, x, y, z) t.cam = H.vec(x, y, z) end
  t.answer.wardrobe = { worn = { top = { id = 7, label = 'Top' } }, list = { { slot = 4, key = 'hat', label = 'Hat' } } }
  t.e.callNui('ready')
  return t, t.e
end

local function nui(t, n, d)
  local r
  t.e.spawn(t.e.nui[n], d or {}, function(x) r = x end)
  t.e.advance(2000)
  return r
end

local function messages(t, action)
  local out = {}
  for _, m in ipairs(t.e.nuiMessages) do if m.action == action then out[#out + 1] = m end end
  return out
end

local function open(t)
  t.e.spawn(t.e.commands.clothes.fn)
  t.e.advance(50)
  local m = messages(t, 'screen')
  return m[#m]
end

H.test('the command opens the screen with the slots, the worn and the carried clothes', function()
  local t, e = new()
  local m = open(t)
  H.eq(m.action, 'screen')
  H.eq(#m.slots, 14)
  H.eq({ m.slots[1].zone, m.slots[8].zone, m.slots[9].zone, m.slots[13].zone, m.slots[14].zone }, { 'head', 'hands', 'body', 'legs', 'feet' })
  H.eq({ m.slots[9].key, m.slots[9].label, m.slots[9].icon }, { 'top', 'Top', 'tops' })
  H.eq(m.data.list[1].slot, 4)
  H.eq({ e.nuiFocus, t.screen }, { true, true })
  e.spawn(e.commands.clothes.fn)
  H.eq({ e.nuiFocus, t.screen }, { false, false })
end)

H.test('the key is the server owner\'s choice', function()
  local _, e = new(function(c) c.Screen.key = 'F6' end)
  H.eq({ e.keyMapping[1], e.keyMapping[3], e.keyMapping[4] }, { 'clothes', 'keyboard', 'F6' })
  local _, e2 = new()
  H.eq(e2.keyMapping[4], '')
end)

H.test('it stays closed while down, in another menu, on another model or before a character is in', function()
  local t, e = new()
  t.busy = true
  open(t)
  H.eq(e.nuiFocus, nil)
  t.busy = false
  t.ped.model = 5
  open(t)
  H.eq(e.nuiFocus, nil)
  t.ped.model = W.MALE
  t.isLoaded = false
  open(t)
  H.eq(e.nuiFocus, nil)
  t.isLoaded = true
  e.spawn(e.Menu.open, 'store')
  local before = #messages(t, 'screen')
  open(t)
  H.eq(#messages(t, 'screen'), before)
end)

H.test('only slot numbers and slot names go to the server', function()
  local t = new()
  open(t)
  t.sentCalls = {}
  nui(t, 'screenWear', { slot = 4, uid = 'x', piece = { li = 9 } })
  H.eq(t.sentCalls[1], { 'wear', 4 })
  nui(t, 'screenTakeOff', { key = 'top', piece = {} })
  nui(t, 'screenStrip', { x = 1 })
  local names = {}
  for _, c in ipairs(t.sentCalls) do if c[1] ~= 'wardrobe' then names[#names + 1] = c end end
  H.eq(names, { { 'wear', 4 }, { 'takeOff', 'top' }, { 'strip' } })
end)

H.test('every action answers with the state of the server', function()
  local t = new()
  open(t)
  t.answer.wear = function() return false, 'full' end
  t.answer.wardrobe = { worn = {}, list = { { slot = 4, key = 'hat' } } }
  local r = nui(t, 'screenWear', { slot = 4 })
  H.eq({ r.ok, #r.data.list }, { false, 1 })
  t.answer.wear = true
  H.ok(nui(t, 'screenWear', { slot = 4 }).ok)
end)

H.test('actions do nothing while the screen is closed', function()
  local t = new()
  t.sentCalls = {}
  for _, n in ipairs({ 'screenWear', 'screenTakeOff', 'screenStrip' }) do H.no(nui(t, n, { slot = 4, key = 'top' }).ok) end
  H.eq(#t.sentCalls, 0)
end)

H.test('using an item opens the screen only when the owner wants that', function()
  local t, e = new(function(c) c.Screen.onUse = true end)
  e.spawn(e.ownExports.useClothing, nil, { slot = 4 })
  e.advance(1000)
  H.eq(#messages(t, 'screen'), 1)
  local t2, e2 = new()
  e2.spawn(e2.ownExports.useClothing, nil, { slot = 4 })
  e2.advance(1000)
  H.eq(#e2.nuiMessages, 0)
  H.ok(t and t2)
end)

H.test('a character switch and a resource stop close it', function()
  local t, e = new()
  open(t)
  t.all(t.unloaded)
  H.eq(e.nuiFocus, false)
  open(t)
  e.fire('onResourceStop', '', 'purefx_wardrobe')
  H.eq(e.nuiFocus, false)
end)

H.test('the menu is the one picked in the app, Mirror without a pick', function()
  H.eq(open((new())).view, 'mirror')
  H.eq(open((new(nil, { ['data/options.json'] = '{"clothing":"tags"}' }))).view, 'tags')
  for _, bad in ipairs({ '{"clothing":"orbit"}', '{"clothing":5}', '[]', 'x' }) do
    H.eq(open((new(nil, { ['data/options.json'] = bad }))).view, 'mirror', bad)
  end
end)

H.test('the ped stands still in front of the camera and is free again after', function()
  local t, e = new()
  open(t)
  H.eq(t.frozen, true)
  H.ok(t.cam)
  e.callNui('screenClose')
  H.eq({ t.frozen, e.nuiFocus }, { false, false })
  e.advance(5)
  t.cam = nil
  e.advance(200)
  H.eq(t.cam, nil)
end)

H.test('Mirror has the ped on the right and turned, Tags in the middle', function()
  local t = new()
  open(t)
  t.e.advance(500)
  local mx, my = t.cam.x, t.cam.y
  H.ok(math.abs(mx) > 0.3 and my > 0.5)
  local t2 = new(nil, { ['data/options.json'] = '{"clothing":"tags"}' })
  open(t2)
  t2.e.advance(500)
  H.ok(math.abs(t2.cam.x - mx) > 0.3)
end)

H.test('the page is told where the body parts are, again only when that changes', function()
  local t, e = new()
  open(t)
  local at = messages(t, 'screenAt')
  H.ok(#at >= 1)
  for _, z in ipairs({ 'head', 'body', 'hands', 'legs', 'feet' }) do H.eq(#at[1].at[z], 2, z) end
  H.ok(at[1].metre > 0)
  e.advance(3000)
  local n = #messages(t, 'screenAt')
  e.advance(1000)
  H.eq(#messages(t, 'screenAt'), n)
  e.GetScreenCoordFromWorldCoord = function(x, _, z) return true, 0.4 + x * 0.1, 0.5 - z * 0.25 end
  e.advance(20)
  H.ok(#messages(t, 'screenAt') > n)
end)

H.test('a body part off the screen is left out', function()
  local t, e = new()
  e.GetScreenCoordFromWorldCoord = function(_, _, z) return z > -0.8, 0.5, 0.5 - z * 0.25 end
  open(t)
  local at = messages(t, 'screenAt')
  H.eq(at[1].at.feet, nil)
  H.ok(at[1].at.head)
end)

H.test('it does not open in a car, dead, down, falling, swimming or climbing', function()
  for _, why in ipairs({ 'IsPedInAnyVehicle', 'IsEntityDead', 'IsPedRagdoll', 'IsPedFalling', 'IsPedSwimming', 'IsPedClimbing' }) do
    local t = new()
    t.off = why
    H.eq(open(t), nil, why)
    H.eq(t.notes[#t.notes], { 'error', 'not_now' }, why)
    H.eq(t.frozen, nil, why)
  end
end)

H.test('it closes when that happens, on a hit and when cuffed', function()
  local ways = {
    function(t) t.off = 'IsPedRagdoll' end,
    function(t) t.off = 'IsPedInAnyVehicle' end,
    function(t) t.health = 180 end,
    function(t) t.busy = true end,
  }
  for i, way in ipairs(ways) do
    local t, e = new()
    open(t)
    e.advance(600)
    H.eq(e.nuiFocus, true, 'open ' .. i)
    way(t)
    e.advance(600)
    H.eq({ e.nuiFocus, t.frozen, t.screen }, { false, false, false }, 'closed ' .. i)
  end
end)

H.test('healing does not close it, and a hit after that does', function()
  local t, e = new()
  t.health = 120
  open(t)
  t.health = 200
  e.advance(600)
  H.eq(e.nuiFocus, true)
  t.health = 190
  e.advance(600)
  H.eq(e.nuiFocus, false)
end)

H.test('the camera tilts and zooms only while it is open, and never goes round the character', function()
  local t, e = new()
  local moves, move = 0, e.Camera.move
  e.Camera.move = function(d) moves = moves + 1 move(d) end
  e.callNui('screenCam', { dy = 100 })
  H.eq(moves, 0)
  open(t)
  e.advance(1000)
  local x, z = t.cam.x, t.cam.z
  e.callNui('screenCam', { dx = 200 })
  e.advance(1000)
  H.ok(math.abs(t.cam.x - x) < 0.01)
  e.callNui('screenCam', { dy = 100 })
  e.advance(1000)
  H.ok(math.abs(t.cam.z - z) > 0.3)
end)

H.test('the store takes over from the open screen', function()
  local t, e = new()
  open(t)
  e.spawn(e.Menu.open, 'store')
  e.advance(100)
  H.eq(#messages(t, 'screenClose'), 1)
  H.eq({ e.nuiFocus, t.frozen }, { true, true })
end)

H.test('the screen stays closed while the character creator or a shop is open, also when that opened meanwhile', function()
  local t, e = new()
  e.Creator = { open = true }
  H.eq(open(t), nil)
  e.Creator.open = false
  t.callWait = 100
  t.e.spawn(e.commands.clothes.fn)
  e.Creator.open = true
  e.advance(1000)
  H.eq({ #messages(t, 'screen'), e.nuiFocus == true }, { 0, false })
end)
