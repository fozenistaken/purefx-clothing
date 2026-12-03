local H = require('harness')
local W = require('pedworld')

local STATUS = { version = 1, open = true, bridges = {}, moves = { files = {}, done = {} } }

local function setup()
  local t = { screen = nil, tried = {}, filmed = {} }
  t.w = W.new({ files = {}, data = {}, exports = { purefx_wardrobe = { isOpen = function() return t.screen end, getPieces = function(...) return t.pieces(...) end,
    getOption = function(name) H.eq(name, 'admin') return 'sides' end,
    tryOn = function(piece, ped) t.tried[#t.tried + 1] = { piece = piece, ped = ped } return true end,
    tryOnCamera = function(d) t.filmed[#t.filmed + 1] = d or 'off' return true end } } })
  t.e = t.w.e
  t.e.Config.AdminPanel = { command = 'wardrobeadmin', key = '' }
  t.dead = false
  t.e.IsEntityDead = function() return t.dead end
  t.times, t.sent = {}, {}
  t.answers = { getStatus = { STATUS } }
  t.e.Bridge.ui.call = function(what, name, ...)
    H.eq(what, 'admin')
    t.sent[#t.sent + 1] = table.pack(name, ...)
    t.times[#t.times + 1] = t.e.now
    if t.slow then t.e.Wait(t.slow) end
    local a = t.answers[name]
    if type(a) == 'function' then return a(...) end
    if a == nil then return true end
    return table.unpack(a)
  end
  t.e.load('admin/client.lua')
  t.e.callNui('adminReady')
  function t.command()
    t.e.spawn(t.e.commands.wardrobeadmin.fn, 0, {})
    t.e.advance(200)
  end
  function t.messages(action)
    local n = 0
    for _, m in ipairs(t.e.nuiMessages) do if m.action == action then n = n + 1 end end
    return n
  end
  function t.ask(d)
    local r = {}
    t.e.spawn(t.e.nui.adminCall, d, function(x) r.answer = x end)
    return r
  end
  return t
end

local function open()
  local t = setup()
  t.command()
  t.sent, t.times = {}, {}
  t.e.advance(1000)
  return t
end

H.test('admin client: opens only after the server said yes', function()
  local t = setup()
  t.answers.getStatus = { false, 'not_allowed' }
  t.command()
  H.eq({ t.messages('admin'), t.e.nuiFocus, t.w.notes }, { 0, nil, { { 'error', 'adm_no' } } })
  t.answers.getStatus = { false, 'failed' }
  t.command()
  H.eq({ t.messages('admin'), t.w.notes[2][2] }, { 0, 'failed' })
  t.answers.getStatus = { STATUS }
  t.command()
  H.eq({ t.messages('admin'), t.e.nuiFocus, t.w.screen }, { 1, true, true })
  H.eq({ t.e.nuiMessages[#t.e.nuiMessages].g, t.e.nuiMessages[#t.e.nuiMessages].layout }, { 'm', 'sides' })
  t.command()
  H.eq(t.messages('admin'), 1)
end)

H.test('admin client: pressing the command twice while the server answers opens it once', function()
  local t = setup()
  t.slow = 300
  t.e.spawn(t.e.commands.wardrobeadmin.fn, 0, {})
  t.e.spawn(t.e.commands.wardrobeadmin.fn, 0, {})
  t.e.advance(2000)
  H.eq({ t.messages('admin'), #t.sent }, { 1, 1 })
end)

H.test('admin client: does not open over another screen, also not one that opened meanwhile', function()
  local t = setup()
  t.screen = 'store'
  t.command()
  H.eq({ t.messages('admin'), #t.sent, t.e.nuiFocus }, { 0, 0, nil })
  t.screen, t.slow = nil, 300
  t.e.spawn(t.e.commands.wardrobeadmin.fn, 0, {})
  t.e.advance(100)
  t.screen = 'starter'
  t.e.advance(1000)
  H.eq({ t.messages('admin'), t.e.nuiFocus }, { 0, nil })
end)

H.test('admin client: not before the page is there', function()
  local t = setup()
  t.e.load('admin/client.lua')
  t.command()
  H.eq(t.messages('admin'), 0)
end)

H.test('admin client: closes when another screen opens and leaves the mouse to it', function()
  local t = open()
  t.screen = 'starter'
  t.e.advance(2000)
  H.eq({ t.messages('adminClose'), t.e.nuiFocus, t.w.screen }, { 1, true, true })
end)

H.test('admin client: closes when the admin dies or something else took the mouse away', function()
  local t = open()
  t.dead = true
  t.e.advance(600)
  t.e.advance(2000)
  H.eq({ t.messages('adminClose'), t.e.nuiFocus, t.w.screen }, { 1, false, false })
  t = open()
  t.e.nuiFocus = false
  t.e.advance(600)
  H.eq(t.messages('adminClose'), 1)
end)

H.test('admin client: the page closes it, and it can be opened again', function()
  local t = open()
  t.e.callNui('adminClose')
  H.eq({ t.messages('adminClose'), t.e.nuiFocus }, { 1, false })
  t.command()
  H.eq({ t.messages('admin'), t.e.nuiFocus }, { 2, true })
  t.e.fire('onResourceStop', '', 'other')
  H.eq(t.e.nuiFocus, true)
  t.e.fire('onResourceStop', '', 'purefx_wardrobe')
  H.eq(t.e.nuiFocus, false)
end)

H.test('admin client: nothing runs while it is closed', function()
  local t = open()
  t.e.callNui('adminClose')
  t.e.advance(1000)
  H.eq(#t.e.threads, 0)
end)

H.test('admin client: calls go one at a time, in order, at least 120 ms apart', function()
  local t = open()
  local a, b, c = t.ask({ call = 'getSlots', args = {}, n = 0 }), t.ask({ call = 'getSales', args = {}, n = 0 }), t.ask({ call = 'getSettings', args = {}, n = 0 })
  t.e.advance(2000)
  H.eq({ t.sent[1][1], t.sent[2][1], t.sent[3][1] }, { 'getSlots', 'getSales', 'getSettings' })
  for i = 2, 3 do H.ok(t.times[i] - t.times[i - 1] >= 120, 'gap ' .. i) end
  H.eq({ a.answer.ok, b.answer.ok, c.answer.ok }, { true, true, true })
  t.slow, t.times = 500, {}
  t.ask({ call = 'getSlots', args = {}, n = 0 })
  t.ask({ call = 'getSales', args = {}, n = 0 })
  t.e.advance(3000)
  H.ok(t.times[2] - t.times[1] >= 500)
end)

H.test('admin client: busy is tried again, four times at most; other refusals are not', function()
  local t = open()
  local left = 2
  t.answers.setSale = function()
    if left == 0 then return true end
    left = left - 1
    return false, 'busy'
  end
  local r = t.ask({ call = 'setSale', args = { ['1'] = 'all', ['2'] = 10 }, n = 2 })
  t.e.advance(3000)
  H.eq({ r.answer.ok, #t.sent }, { true, 3 })
  left, t.sent = 99, {}
  r = t.ask({ call = 'setSale', args = { ['1'] = 'all', ['2'] = 10 }, n = 2 })
  t.e.advance(3000)
  H.eq({ r.answer.ok, r.answer.why, #t.sent }, { false, 'busy', 5 })
  t.sent, t.answers.setSale = {}, { false, 'not_allowed' }
  r = t.ask({ call = 'setSale', args = {}, n = 0 })
  t.e.advance(3000)
  H.eq({ r.answer.why, #t.sent }, { 'not_allowed', 1 })
end)

H.test('admin client: an error in one call does not stop the next', function()
  local t = open()
  t.answers.getSales = function() error('gone') end
  local a, b = t.ask({ call = 'getSales', args = {}, n = 0 }), t.ask({ call = 'getSlots', args = {}, n = 0 })
  t.e.advance(2000)
  H.eq({ a.answer.ok, a.answer.why, b.answer.ok }, { false, 'failed', true })
end)

H.test('admin client: an argument that is nothing stays in its place', function()
  local t = open()
  t.answers.setStore = { 'store:new' }
  local r = t.ask({ call = 'setStore', args = { ['2'] = { radius = 3 } }, n = 2 })
  t.e.advance(500)
  H.eq({ t.sent[1].n, t.sent[1][2], t.sent[1][3].radius }, { 3, nil, 3 })
  H.eq(r.answer.data, 'store:new')
  t.ask({ call = 'setPrice', args = { ['1'] = { key = 'm:base:11:1' } }, n = 2 })
  t.e.advance(500)
  H.eq(t.sent[2].n, 3)
end)

H.test('admin client: only the calls of the panel are passed on, and every callback answers', function()
  local t = open()
  for _, d in ipairs({ { call = 'registerStore', args = {}, n = 0 }, { call = 'nope', args = {}, n = 0 }, { call = 5 }, { call = 'getLog', args = {}, n = 99 }, { call = 'getLog', args = {}, n = -1 },
    { call = 'getLog', args = 'x', n = 1 }, { call = 'getLog', args = {} }, {} }) do
    local r = t.ask(d)
    H.eq({ r.answer.ok, r.answer.why }, { false, 'value' })
  end
  H.eq(t.ask('text').answer.why, 'value')
  t.e.callNui('adminClose')
  H.eq(t.ask({ call = 'getSlots', args = {}, n = 0 }).answer.why, 'not_now')
  H.eq(#t.sent, 0)
end)

H.test('admin client: places come to the page as plain numbers', function()
  local t = open()
  t.answers.getStores = { { { id = 'config:1', coords = H.vec(1, 2, 3), radius = 3.0 } } }
  local r = t.ask({ call = 'getStores', args = { ['1'] = true }, n = 1 })
  t.e.advance(500)
  local c = r.answer.data[1].coords
  H.eq({ c.x, c.y, c.z, getmetatable(c) }, { 1, 2, 3, nil })
end)

local function withModels(load)
  local t = open()
  t.made, t.gone, t.asked = {}, {}, {}
  local frozen, unseen = {}, {}
  t.e.RequestModel = function(m) t.model = m end
  t.e.HasModelLoaded = function() return load end
  t.e.SetModelAsNoLongerNeeded = function() end
  t.e.CreatePed = function(_, model, _, _, z, _, network, host)
    t.made[#t.made + 1] = { model = model, z = z, network = network, host = host }
    return 77
  end
  t.e.SetEntityVisible = function(p, on) unseen[p] = not on end
  t.e.SetEntityCollision = function() end
  t.e.FreezeEntityPosition = function(p, on) frozen[p] = on end
  t.e.DeleteEntity = function(p) t.gone[#t.gone + 1] = p end
  t.pieces = function(g, cat, ped)
    t.asked[#t.asked + 1] = { g, cat, ped }
    if cat == 'nope' then return nil end
    if g == 'm' and not ped then return { { key = 'm:base:11:0' } } end
    if ped == 77 then
      H.eq({ frozen[77], unseen[77] }, { true, true })
      if cat == 'broken' then error('gone') end
      return { { key = 'f:base:11:0' } }
    end
  end
  function t.list(g, cat)
    local r = {}
    t.e.spawn(t.e.nui.adminPieces, { g = g, cat = cat }, function(x) r.answer = x end)
    t.e.advance(8000)
    return r.answer
  end
  return t
end

H.test('admin client: pieces of the own model need no other ped', function()
  local t = withModels(true)
  H.eq(t.list('m', 'tops').data[1].key, 'm:base:11:0')
  H.eq(#t.made, 0)
  H.eq(t.list('m', 'nope'), { ok = false, why = 'category' })
  H.eq(#t.made, 0)
end)

H.test('admin client: pieces of the other model come from a ped only this player has, deleted after', function()
  local t = withModels(true)
  H.eq(t.list('f', 'tops').data[1].key, 'f:base:11:0')
  H.eq({ #t.made, t.made[1].model, t.made[1].network, t.made[1].host, t.made[1].z }, { 1, H.joaat('mp_f_freemode_01'), false, false, -20.0 })
  H.eq(t.gone, { 77 })
  H.eq(t.list('f', 'broken'), { ok = false, why = 'category' })
  H.eq(t.gone, { 77, 77 })
end)

H.test('admin client: a model that does not load ends the question', function()
  local t = withModels(false)
  H.eq(t.list('f', 'tops'), { ok = false, why = 'category' })
  H.eq({ #t.made, #t.gone }, { 0, 0 })
end)

H.test('admin client: pieces only while open and for valid questions', function()
  local t = withModels(true)
  H.eq(t.list('x', 'tops').why, 'value')
  H.eq(t.list('m', 5).why, 'value')
  t.e.callNui('adminClose')
  H.eq(t.list('m', 'tops').why, 'not_now')
  H.eq(#t.asked, 0)
end)

H.test('admin client: own position, streets, waypoint', function()
  local t = open()
  t.e.GetEntityCoords = function() return H.vec(10, 20, 30) end
  t.e.GetStreetNameAtCoord = function(x) return x, 0 end
  t.e.GetStreetNameFromHashKey = function(h) return 'Street ' .. math.floor(h) end
  local marks = {}
  t.e.SetNewWaypoint = function(x, y) marks[#marks + 1] = { x, y } end
  H.eq(t.e.callNui('adminHere'), { x = 10, y = 20, z = 30 })
  local r = t.e.callNui('adminPlaces', { list = { { x = 10, y = 20, z = 40 }, { x = 'a', y = 1, z = 1 }, { x = 5, y = 0 / 0, z = 1 } } }).list
  H.eq({ r[1].street, r[1].metres, r[2].street, r[3].street }, { 'Street 10', 10.0, nil, nil })
  H.eq(t.e.callNui('adminPlaces', {}).list, {})
  t.e.callNui('adminMark', { x = 5, y = 6 })
  t.e.callNui('adminMark', { x = 'a', y = 6 })
  t.e.callNui('adminMark', { x = 1 / 0, y = 6 })
  H.eq(#marks, 1)
  t.e.callNui('adminClose')
  t.e.callNui('adminMark', { x = 5, y = 6 })
  H.eq({ #marks, next(t.e.callNui('adminHere')) }, { 1, nil })
end)

local function withDoll(load)
  local t = withModels(load == nil or load)
  t.hidden = 0
  t.e.SetPedDefaultComponentVariation = function() end
  t.e.SetPedHeadBlendData = function() end
  t.e.SetBlockingOfNonTemporaryEvents = function() end
  t.e.SetEntityLocallyInvisible = function(p) if p == 1 then t.hidden = t.hidden + 1 end end
  t.tried, t.filmed = {}, {}
  function t.look(d)
    t.e.spawn(t.e.nui.adminLook, d, function() end)
    t.e.advance(100)
  end
  return t
end
local ONE = { { key = 'm:base:11:3', tex = 2 } }

H.test('admin client: a piece of the own model is tried on the own character, with the camera', function()
  local t = withDoll()
  t.look({ g = 'm', list = ONE, cam = { category = 'tops', tx = 0.2 } })
  H.eq({ #t.tried, t.tried[1].piece, t.tried[1].ped, #t.made }, { 1, ONE, nil, 0 })
  H.eq({ t.filmed[1].category, t.filmed[1].tx, t.filmed[1].ped }, { 'tops', 0.2, nil })
  t.look({ list = {}, cam = { stand = { x = 0.2, y = 0.5, h = 0.8 } } })
  H.eq({ t.tried[2].piece, t.filmed[2].stand.x }, { nil, 0.2 })
end)

H.test('admin client: the other model is a ped only this player sees, and the own character is hidden meanwhile', function()
  local t = withDoll()
  t.look({ g = 'f', list = { { key = 'f:base:11:1', tex = 0 } }, cam = { category = 'tops', tx = 0.2 } })
  H.eq({ #t.made, t.made[1].model, t.made[1].network }, { 1, H.joaat('mp_f_freemode_01'), false })
  H.eq({ t.tried[1].piece, t.tried[2].ped, t.filmed[1].ped }, { nil, 77, 77 })
  H.ok(t.hidden > 0)
  t.look({ g = 'f', list = {}, cam = { stand = { x = 0.2 } } })
  H.eq({ #t.made, t.tried[4].ped }, { 1, 77 })
  t.look({ g = 'm', list = ONE, cam = { category = 'tops' } })
  H.eq({ t.gone, t.tried[5].ped, t.filmed[3].ped }, { { 77 }, nil, nil })
  local n = t.hidden
  t.e.advance(1000)
  H.eq(t.hidden, n)
end)

H.test('admin client: a whole outfit of the own model is shown on a bare ped too', function()
  local t = withDoll()
  t.look({ g = 'm', bare = true, list = ONE, cam = { stand = { x = 0.2 } } })
  H.eq({ #t.made, t.made[1].model, t.tried[2].ped }, { 1, H.joaat('mp_m_freemode_01'), 77 })
end)

H.test('admin client: closing puts everything back', function()
  local t = withDoll()
  t.look({ g = 'f', list = {}, cam = { stand = { x = 0.2 } } })
  t.tried, t.filmed = {}, {}
  t.e.callNui('adminClose')
  H.eq({ #t.tried, t.tried[1].piece, t.tried[1].ped, t.filmed, t.gone }, { 1, nil, nil, { 'off' }, { 77 } })
  t.look({ g = 'm', list = ONE, cam = {} })
  H.eq(#t.tried, 1)
  t.e.advance(1000)
  H.eq(#t.e.threads, 0)
end)

H.test('admin client: a model that loads after the panel closed leaves no ped behind', function()
  local t = withDoll()
  local ready = false
  t.e.HasModelLoaded = function() return ready end
  t.e.spawn(t.e.nui.adminLook, { g = 'f', list = {} }, function() end)
  t.e.advance(100)
  t.e.callNui('adminClose')
  ready = true
  t.e.advance(500)
  H.eq({ #t.made, t.gone }, { 1, { 77 } })
end)

H.test('admin client: what the page sends is cleaned; no preview in a car', function()
  local t = withDoll()
  local many = {}
  for i = 1, 30 do many[i] = { key = 'm:base:11:' .. i, tex = 'x' } end
  t.look({ g = 'm', list = many })
  H.eq({ #t.tried[1].piece, t.tried[1].piece[1].tex }, { 20, 0 })
  t.look({ g = 'm', list = { 5, { key = 6 }, { key = 'm:base:11:1', tex = 1 } } })
  H.eq(t.tried[2].piece, { { key = 'm:base:11:1', tex = 1 } })
  t.look('text')
  H.eq(#t.tried, 2)
  t.e.spawn(t.e.nui.adminCam, { turn = 4, stand = { x = 9 }, ped = 5 }, function() end)
  H.eq({ t.filmed[1].turn, t.filmed[1].stand, t.filmed[1].ped }, { 4, nil, nil })
  t.e.IsPedInAnyVehicle = function() return true end
  t.look({ g = 'm', list = ONE, cam = {} })
  t.e.spawn(t.e.nui.adminCam, { turn = 4 }, function() end)
  H.eq({ #t.tried, #t.filmed }, { 2, 1 })
end)

H.test('admin client: a change by someone else reaches an open panel only', function()
  local t = open()
  t.e.fire('purefx_wardrobe:changed', '', 'store', 'store:a')
  t.e.fire('purefx_wardrobe:changed', '', 'price')
  H.eq({ t.messages('adminChanged'), t.e.nuiMessages[#t.e.nuiMessages].kind }, { 2, 'price' })
  t.e.callNui('adminClose')
  t.e.fire('purefx_wardrobe:changed', '', 'store', 'store:a')
  H.eq(t.messages('adminChanged'), 2)
end)
