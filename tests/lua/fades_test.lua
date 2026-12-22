local H = require('harness')

local function world()
  local w = { decor = {} }
  local function h(s) return H.joaat(s:lower()) end
  local e = H.new({ side = 'client', globals = {
    PlayerPedId = function() return 1 end,
    GetPedDecorations = function(p)
      if p ~= 1 then return nil end
      local out = {}
      for i, d in ipairs(w.decor) do out[i] = { d[1], d[2] } end
      return out
    end,
    ClearPedDecorationsLeaveScars = function() w.decor = {} end,
    AddPedDecorationFromHashes = function(_, c, o) w.decor[#w.decor + 1] = { c, o } end,
  } })
  e.load('shared/look.lua')
  e.load('client/ped.lua')
  w.fade = { h('mphipster_overlays'), h('FM_Hair_Fuzz') }
  local function ink(n) return { collection = 'ink_overlays', name = n, zone = 'ZONE_TORSO' } end
  local function on(n)
    for _, d in ipairs(w.decor) do if d[1] == h('ink_overlays') and d[2] == h(n) then return true end end
    return false
  end
  local function faded()
    for _, d in ipairs(w.decor) do if d[1] == w.fade[1] and d[2] == w.fade[2] then return true end end
    return false
  end
  return e, w, ink, on, faded, h
end

H.test('fades: opening, changing, paying and cancelling in the parlour keep the hair fade and every other decoration', function()
  local e, w, ink, on, faded, h = world()
  local badge = { h('multiplayer_overlays'), h('FM_CREW_M_000_A') }
  w.decor = { w.fade, { h('ink_overlays'), h('A') }, { h('ink_overlays'), h('B') }, badge }
  local saved = { ink('A'), ink('B') }
  e.Ped.knowTattoos(1, saved)
  e.Ped.setTattoos(1, { ink('A'), ink('C') })
  H.eq({ faded(), on('A'), on('B'), on('C'), #w.decor }, { true, true, false, true, 4 })
  e.Ped.setTattoos(1, { ink('A'), ink('C'), ink('D') })
  H.eq({ faded(), on('D'), #w.decor }, { true, true, 5 })
  e.Ped.setTattoos(1, saved)
  H.eq({ faded(), on('A'), on('B'), on('C'), on('D'), #w.decor }, { true, true, true, false, false, 4 })
  H.eq(w.decor[1], w.fade)
end)

H.test('fades: a ped the client cannot read keeps working with the tattoos alone', function()
  local e, w, ink, on = world()
  e.Ped.setTattoos(5, { ink('A') })
  H.ok(on('A'))
end)

H.test('fades: the parlour tells the ped which tattoos are saved when it opens, and cancel puts exactly those back', function()
  local known, put = nil, nil
  local e = H.new({ side = 'client', globals = { PlayerPedId = function() return 1 end, FreezeEntityPosition = function() end, ClearPedTasks = function() end,
    RequestStreamedTextureDict = function() end, HasStreamedTextureDictLoaded = function() return true end, SetStreamedTextureDictAsNoLongerNeeded = function() end } })
  e.Config, e.Texts = { Locale = 'en', CreatorOptions = { steps = {} } }, {}
  e.load('shared/look.lua')
  local head = { headBlend = {}, faceFeatures = {}, headOverlays = {}, hair = { style = 1 }, eyeColor = 0 }
  e.Ped = { gender = function() return 'm' end, getHead = function() return e.Look.clean(head) end, headChoices = function() return {} end,
    knowTattoos = function(_, list) known = list end, setHead = function(_, h) put = h end }
  e.Menu = { isOpen = function() return false end }
  e.Bridge = { onReady = function() end, ui = { clearPrompt = function() end, screen = function() end } }
  e.Camera = { on = function() end, off = function() end, preset = function() end }
  e.Hair = { pause = function() end }
  e.load('client/creator.lua')
  local saved = { { collection = 'ink_overlays', name = 'A', zone = 'ZONE_TORSO' } }
  H.ok(e.Creator.start({ exit = true, tattoos = saved, shop = { kind = 'tattoo' }, onSave = function() return true end }))
  H.eq(known, saved)
  e.callNui('creatorExit')
  H.eq(put.tattoos, saved)
end)

H.test('fades: a new fade replaces the old one, keeps the tattoos, and is read back from the ped', function()
  local w = { decor = {} }
  local e = H.new({ side = 'client', files = { ['data/tattoos.json'] = '{"tattoos":[{"collection":"mp_overlays","name":"FM_M_Hair_001_a","zone":"ZONE_HEAD","type":"tattoo","gender":"m"},{"collection":"mp_overlays","name":"FM_M_Hair_003_a","zone":"ZONE_HEAD","type":"tattoo","gender":"m"},{"collection":"ink","name":"Skull","zone":"ZONE_HEAD","type":"tattoo","gender":"m","label":"L"}]}' },
    globals = { PlayerPedId = function() return 1 end, GetPedDecorations = function() local out = {} for i, d in ipairs(w.decor) do out[i] = d end return out end,
      ClearPedDecorationsLeaveScars = function() w.decor = {} end, AddPedDecorationFromHashes = function(_, c, o) w.decor[#w.decor + 1] = { c, o } end } })
  e.load('shared/look.lua')
  e.load('client/ped.lua')
  local h = H.joaat
  w.decor = { { h('mp_overlays'), h('FM_M_Hair_001_a') }, { h('ink'), h('Skull') } }
  e.Ped.setFade(1, { collection = 'mp_overlays', name = 'FM_M_Hair_003_a' })
  H.eq(w.decor, { { h('mp_overlays'), h('FM_M_Hair_003_a') }, { h('ink'), h('Skull') } })
  H.eq(e.Ped.fades('m'), { { c = 'mp_overlays', n = 'FM_M_Hair_001_a' }, { c = 'mp_overlays', n = 'FM_M_Hair_003_a' } })
  e.Ped.setFade(1, false)
  H.eq(w.decor, { { h('ink'), h('Skull') } })
end)

H.test('tattoos: the ped knows the ones put on with the face at login', function()
  local e, _, ink = world()
  e.Ped.setTattoos(1, { ink('A') })
  H.eq({ e.Ped.tattoos(1)[1].name, #e.Ped.tattoos(2) }, { 'A', 0 })
end)
