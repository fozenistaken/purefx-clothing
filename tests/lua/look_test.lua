local H = require('harness')

local function env()
  local e = H.new({ side = 'server' })
  e.load('shared/look.lua')
  return e.Look
end

local function sample(Look)
  local head = { headBlend = { shapeFirst = 25, shapeSecond = 13, shapeThird = 0, skinFirst = 25, skinSecond = 13, skinThird = 0, shapeMix = 0.55, skinMix = 0.4, thirdMix = 0 },
    faceFeatures = {}, headOverlays = {}, hair = { style = 4, texture = 1, color = 3, highlight = 9, coll = 'mp_m_freemode_01', li = 4 }, eyeColor = 6 }
  for _, k in ipairs(Look.FEATURES) do head.faceFeatures[k] = 0 end
  for _, k in ipairs(Look.OVERLAYS) do head.headOverlays[k] = { style = 0, opacity = 0, color = 0, secondColor = 0 } end
  head.faceFeatures.noseWidth = 0.4
  head.headOverlays.beard = { style = 6, opacity = 0.8, color = 2, secondColor = 0 }
  return head
end

H.test('look: a good look comes back the same', function()
  local Look = env()
  local head = sample(Look)
  H.eq(Look.clean(head), head)
end)

H.test('look: out of range values are clamped, odd ones fall back, nothing extra is kept', function()
  local Look = env()
  local head = sample(Look)
  head.headBlend.shapeFirst, head.headBlend.shapeMix = 99, 3
  head.faceFeatures.noseWidth, head.faceFeatures.chinHole = 7, 0 / 0
  head.headOverlays.beard = { style = -4, opacity = 'x', color = 200 }
  head.hair.coll, head.extra = 'bad name;', true
  head.eyeColor = 40
  local out = Look.clean(head)
  H.eq({ out.headBlend.shapeFirst, out.headBlend.shapeMix }, { 45, 1 })
  H.eq({ out.faceFeatures.noseWidth, out.faceFeatures.chinHole }, { 1, 0 })
  H.eq(out.headOverlays.beard, { style = 0, opacity = 0, color = 63, secondColor = 0 })
  H.eq({ out.hair.coll, out.hair.li, out.extra, out.eyeColor }, { nil, nil, nil, 31 })
end)

H.test('look: a missing part is refused', function()
  local Look = env()
  for _, part in ipairs({ 'headBlend', 'faceFeatures', 'headOverlays', 'hair' }) do
    local head = sample(Look)
    head[part] = nil
    H.eq({ Look.clean(head) }, { nil, 'look' })
  end
  H.eq({ Look.clean('x') }, { nil, 'look' })
end)

H.test('look: WHIP shape there and back keeps the face; WHIP has no own skin parents or body blemishes', function()
  local Look = env()
  local head = Look.clean(sample(Look))
  local w = Look.toWhip(head, { model = 'mp_m_freemode_01', components = { a = 1 } })
  H.eq(w.headBlend, { mom = 25, dad = 13, grandparent = 0, faceWeight = 0.55, skinWeight = 0.4, thirdWeight = 0 })
  H.eq({ w.faceFeatures[1], #w.faceFeatures, w.model, w.components.a }, { 0.4, 20, 'mp_m_freemode_01', 1 })
  H.eq(w.overlays.beard, { type = 6, opacity = 0.8, color = 2, color2 = 0 })
  H.eq({ w.overlays.eyebrows.type, w.overlays.makeup ~= nil, w.overlays.moles ~= nil, w.overlays.bodyBlemishes }, { 255, true, true, nil })
  local back = Look.fromWhip(w)
  H.eq(back.faceFeatures, head.faceFeatures)
  H.eq(back.headOverlays.beard, head.headOverlays.beard)
  H.eq(back.headBlend, head.headBlend)
end)

H.test('look: merge puts the head on a saved skin and keeps its clothes', function()
  local Look = env()
  local head = Look.clean(sample(Look))
  local skin = { model = 'mp_m_freemode_01', components = { { component_id = 11, drawable = 5 } }, hair = { style = 1, fade = 'x' }, tattoos = { ZONE_TORSO = {} } }
  local out = Look.merge(skin, head)
  H.eq({ out.model, out.components[1].drawable, out.tattoos ~= nil, out.hair.style, out.hair.fade, out.eyeColor }, { 'mp_m_freemode_01', 5, true, 4, 'x', 6 })
  H.eq(skin.hair.style, 1)
end)
