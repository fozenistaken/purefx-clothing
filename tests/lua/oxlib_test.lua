local H = require('harness')

local function server()
  local L = { cb = {}, commands = {} }
  local e = H.new({ globals = { lib = {
    callback = { register = function(n, fn) L.cb[n] = fn end },
    addCommand = function(n, o, fn) L.commands[n] = { o, fn } end,
  } } })
  e.Config = { Locale = 'en' }
  e.load('shared/bridge.lua')
  e.load('shared/locale.lua')
  e.load('server/guard.lua')
  e.load('bridge/ui/common.lua')
  e.load('bridge/ui/oxlib.lua')
  return e.Bridge.build('ui', 'oxlib', 'server'), L, e
end

H.test('ox_lib server: the whole contract', function()
  local b, _, e = server()
  H.ok(e.Bridge.checkPart('ui', b, 'server'))
end)

H.test('ox_lib: a call is rate limited, checked for place, and answers', function()
  local b, L, e = server()
  local near = true
  b.register('x', { rate = 500, near = function() return near end }, function(src, a) return src, a end)
  local cb = L.cb['purefx_wardrobe:x']
  H.eq({ cb(3, 'y') }, { 3, 'y' })
  H.eq({ cb(3, 'y') }, { false, 'busy' })
  e.advance(600)
  near = false
  H.eq({ cb(3, 'y') }, { false, 'far' })
end)

H.test('ox_lib: a notice is text from the locale', function()
  local b, _, e = server()
  b.notify(4, 'error', 'room_limit', 7)
  H.eq(e.sent[1].name, 'ox_lib:notify')
  H.eq(e.sent[1].src, 4)
  H.eq(e.sent[1].args[1].description, 'You can save 7 outfits. Delete one first.')
end)

H.test('ox_lib: the command is not tied to a group name', function()
  local b, L = server()
  b.command('clothingmenu', { help = 'h', params = { { name = 'id', type = 'number', help = 'p', optional = true } } }, function() end)
  H.eq(L.commands.clothingmenu[1].restricted, nil)
  H.eq(L.commands.clothingmenu[1].params[1].optional, true)
end)

local function client(opts)
  opts = opts or {}
  local S = { points = {}, text = nil, onCache = {}, await = function() return true end, notes = {}, zones = {}, radial = {} }
  local exports = {
    ox_target = { addSphereZone = function(z) S.zones[#S.zones + 1] = z return #S.zones end, removeZone = function(id) S.zones[id].gone = true end },
    ['qb-target'] = { AddCircleZone = function(name, c, r, o, t) S.zones[#S.zones + 1] = { name = name, coords = c, radius = r, options = o, target = t } end,
      RemoveZone = function(name) for _, z in ipairs(S.zones) do if z.name == name then z.gone = true end end end },
    ['qb-radialmenu'] = { AddOption = function(d, id) S.radial[id] = d end, RemoveOption = function(id) S.radial[id] = nil end },
  }
  local e = H.new({ side = 'client', resources = opts.resources, exports = exports, globals = { lib = {
    addRadialItem = opts.oxRadial and function(item) S.radial[item.id] = item end or nil,
    removeRadialItem = opts.oxRadial and function(id) S.radial[id] = nil end or nil,
    callback = { await = function(n, d, ...) return S.await(n, d, ...) end },
    notify = function(o) S.notes[#S.notes + 1] = o end,
    points = { new = function(p) S.points[#S.points + 1] = p p.remove = function() p.removed = true end return p end },
    showTextUI = function(t) S.text = t end,
    hideTextUI = function() S.text = nil end,
    onCache = function(k, fn) S.onCache[k] = fn end,
  }, cache = { ped = 1 }, IsControlJustReleased = function() return S.pressed end, AddBlipForCoord = function() S.blips = (S.blips or 0) + 1 return 1 end } })
  for _, n in ipairs({ 'SetBlipSprite', 'SetBlipColour', 'SetBlipScale', 'SetBlipAsShortRange', 'BeginTextCommandSetBlipName', 'AddTextComponentSubstringPlayerName', 'EndTextCommandSetBlipName' }) do e[n] = function() end end
  e.Config = { Locale = 'en', Blip = { sprite = 73, colour = 47, scale = 0.7 }, Interact = opts.interact or 'auto', Radial = opts.radial == true }
  e.load('shared/bridge.lua')
  e.load('shared/locale.lua')
  e.load('bridge/ui/common.lua')
  e.load('bridge/ui/oxlib.lua')
  return e.Bridge.build('ui', 'oxlib', 'client'), S, e
end

H.test('ox_lib client: the whole contract', function()
  local b, _, e = client()
  H.ok(e.Bridge.checkPart('ui', b, 'client'))
end)

H.test('ox_lib client: a call that times out is a refusal, not an error', function()
  local b, S = client()
  S.await = function() error('timed out') end
  H.eq({ b.call('wear', 1) }, { false, 'failed' })
end)

H.test('ox_lib client: a spot shows its prompt and answers E', function()
  local b, S = client()
  local used, allowed = 0, true
  local spot = b.spot({ id = 's', coords = H.vec(0, 0, 0), radius = 2.0, label = 'Store', canUse = function() return allowed end, onUse = function() used = used + 1 end })
  local p = S.points[1]
  p:onEnter()
  H.eq(S.text, '[E] Store')
  p:nearby()
  H.eq(used, 0)
  S.pressed = true
  p:nearby()
  H.eq({ used, S.text }, { 1, nil })
  allowed = false
  p:nearby()
  H.eq(used, 1)
  spot.remove()
  H.ok(p.removed)
end)

H.test('ox_lib client: leaving a spot hides its prompt', function()
  local b, S = client()
  b.spot({ id = 's', coords = H.vec(0, 0, 0), radius = 2.0, label = 'Store', canUse = function() return true end, onUse = function() end })
  S.points[1]:onEnter()
  S.points[1]:onExit()
  H.eq(S.text, nil)
end)

H.test('ox_lib client: a changed ped is told', function()
  local b, S = client()
  local n = 0
  b.onPedChanged(function() n = n + 1 end)
  S.onCache.ped(2)
  H.eq(n, 1)
end)

local function spotOf(b, used, allowed)
  return b.spot({ id = 'store1', coords = H.vec(1, 2, 3), radius = 3.0, label = 'Store', icon = 'shirt', canUse = function() return allowed.v end, onUse = function() used.n = used.n + 1 end })
end

H.test('ox_lib client: with ox_target running a place is a target zone with the same check and action, and no E prompt', function()
  local b, S = client({ resources = { ox_target = 'started', ['qb-target'] = 'started' } })
  local used, allowed = { n = 0 }, { v = true }
  local spot = spotOf(b, used, allowed)
  local z = S.zones[1]
  H.eq({ #S.points, z.coords.x, z.radius, z.options[1].label, z.options[1].icon, z.options[1].name }, { 0, 1, 3.0, 'Store', 'fa-solid fa-shirt', 'purefx_wardrobe:store1' })
  H.eq(z.options[1].canInteract(), true)
  allowed.v = false
  H.eq(z.options[1].canInteract(), false)
  z.options[1].onSelect({})
  H.eq(used.n, 1)
  spot.remove()
  H.ok(z.gone)
end)

H.test('ox_lib client: qb-target gets a circle zone; Interact = key keeps the E prompt even with a target running', function()
  local b, S = client({ resources = { ['qb-target'] = 'started' } })
  local used, allowed = { n = 0 }, { v = true }
  local spot = spotOf(b, used, allowed)
  local z = S.zones[1]
  H.eq({ z.name, z.radius, z.target.options[1].label, z.target.options[1].canInteract() }, { 'purefx_wardrobe:store1', 3.0, 'Store', true })
  z.target.options[1].action()
  H.eq(used.n, 1)
  spot.remove()
  H.ok(z.gone)
  b, S = client({ resources = { ox_target = 'started' }, interact = 'key' })
  spotOf(b, used, allowed)
  H.eq({ #S.zones, #S.points }, { 0, 1 })
end)

H.test('ox_lib client: with Radial on, the place is in the radial menu while the player is inside it', function()
  local b, S, e = client({ radial = true, oxRadial = true })
  local used, allowed = { n = 0 }, { v = true }
  local spot = spotOf(b, used, allowed)
  S.points[1]:onEnter()
  local item = S.radial['purefx_wardrobe:store1']
  H.eq({ item.label, item.icon }, { 'Store', 'shirt' })
  item.onSelect()
  H.eq(used.n, 1)
  S.points[1]:onExit()
  H.eq(S.radial['purefx_wardrobe:store1'], nil)
  b, S, e = client({ radial = true, resources = { ['qb-radialmenu'] = 'started' } })
  spot = spotOf(b, used, allowed)
  S.points[1]:onEnter()
  local q = S.radial['purefx_wardrobe:store1']
  H.eq({ q.title, q.type, q.event, q.action }, { 'Store', 'client', 'purefx_wardrobe:radial', nil })
  e.fire('purefx_wardrobe:radial', '', q)
  H.eq(used.n, 2)
  spot.remove()
  H.eq(S.radial['purefx_wardrobe:store1'], nil)
end)
