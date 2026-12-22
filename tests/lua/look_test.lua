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

H.test('look: a shop sees only its own services changed, and a hidden overlay is no change', function()
  local Look = env()
  local from = Look.clean(sample(Look))
  local to = Look.clean(sample(Look))
  to.hair.color, to.headOverlays.beard.color, to.faceFeatures.noseWidth, to.headBlend.shapeFirst = 5, 7, -0.2, 3
  to.headOverlays.blush.style = 4
  H.eq(Look.changed('barber', from, to), { 'hairColour', 'beard' })
  H.eq(Look.changed('surgeon', from, to), { 'nose' })
  to.eyeColor = 2
  H.eq(Look.changed('surgeon', from, to), { 'nose', 'eyes_mouth' })
  H.eq(Look.changed('barber', from, from), {})
  H.eq(Look.changed('nowhere', from, to), {})
end)

H.test('look: the same hair is no change when the page or a new pack writes its place another way', function()
  local Look = env()
  local from, to = Look.clean(sample(Look)), Look.clean(sample(Look))
  from.hair.coll, to.hair.coll, to.hair.style = '', 'base', 7
  H.eq(Look.changed('barber', from, to), {})
  from.hair.coll, to.hair.coll = 'Mp_M_X', 'mp_m_x'
  H.eq(Look.changed('barber', from, to), {})
  to.hair.li = from.hair.li + 1
  H.eq(Look.changed('barber', from, to), { 'hair' })
  from.hair.coll, from.hair.li, to.hair.style = nil, nil, from.hair.style
  H.eq(Look.changed('barber', from, to), {})
end)

H.test('look: a shop takes only its own services from the new look', function()
  local Look = env()
  local from = Look.clean(sample(Look))
  local to = Look.clean(sample(Look))
  to.hair.style, to.hair.coll, to.hair.li, to.hair.color = 9, 'mp_m_x', 2, 5
  to.headOverlays.beard.color, to.faceFeatures.noseWidth, to.headBlend.shapeFirst, to.eyeColor = 7, -0.2, 3, 1
  local out = Look.take('barber', from, to)
  H.eq({ out.hair.style, out.hair.coll, out.hair.li, out.hair.color, out.headOverlays.beard.color }, { 9, 'mp_m_x', 2, 5, 7 })
  H.eq({ out.faceFeatures.noseWidth, out.headBlend.shapeFirst, out.eyeColor }, { 0.4, 25, 6 })
  out = Look.take('surgeon', from, to)
  H.eq({ out.faceFeatures.noseWidth, out.eyeColor, out.hair.style, out.headOverlays.beard.color }, { -0.2, 1, 4, 2 })
  H.eq(from.hair.style, 4)
end)

H.test('look: tattoos are kept in order, bad and repeated ones are dropped, and a look may have none', function()
  local Look = env()
  local head = sample(Look)
  head.tattoos = { { collection = 'mpbeach_overlays', name = 'MP_Bea_M_Back_000', zone = 'ZONE_TORSO' }, { collection = 'bad name', name = 'x' },
    { collection = 'mpbeach_overlays', name = 'mp_bea_m_back_000', zone = 'ZONE_TORSO' }, { collection = 'a', name = 'B', zone = 'ZONE_NOPE' }, 'x' }
  H.eq(Look.clean(head).tattoos, { { collection = 'mpbeach_overlays', name = 'MP_Bea_M_Back_000', zone = 'ZONE_TORSO' }, { collection = 'a', name = 'B', zone = '' } })
  head.tattoos = nil
  H.eq(Look.clean(head).tattoos, nil)
end)

H.test('look: illenium tattoos are read by body, and written back beside its own hair fades', function()
  local Look = env()
  local skin = sample(Look)
  skin.model = 'mp_f_freemode_01'
  skin.tattoos = { ZONE_TORSO = { { collection = 'mpbeach_overlays', hashMale = 'MP_M', hashFemale = 'MP_F', name = 'x', opacity = 0.5 } }, ZONE_HAIR = { { collection = 'c', hashMale = 'H', hashFemale = 'H' } } }
  H.eq(Look.clean(skin).tattoos, { { collection = 'mpbeach_overlays', name = 'MP_F', zone = 'ZONE_TORSO' } })
  local head = Look.clean(sample(Look))
  local kept = Look.merge(skin, head)
  H.eq(kept.tattoos, skin.tattoos)
  head.tattoos = { { collection = 'mpbiker_overlays', name = 'MP_MP_Biker_Tat_000_F', zone = 'ZONE_LEFT_ARM' } }
  local out = Look.merge(skin, head)
  H.eq(out.tattoos.ZONE_HAIR, skin.tattoos.ZONE_HAIR)
  H.eq(out.tattoos.ZONE_TORSO, nil)
  H.eq(out.tattoos.ZONE_LEFT_ARM, { { collection = 'mpbiker_overlays', name = 'MP_MP_Biker_Tat_000_F', label = 'MP_MP_Biker_Tat_000_F', hashMale = 'MP_MP_Biker_Tat_000_F', hashFemale = 'MP_MP_Biker_Tat_000_F', zone = 'ZONE_LEFT_ARM', opacity = 0.1 } })
end)

H.test('look: WHIP tattoos go both ways, and the tattoo shop changes and takes only tattoos', function()
  local Look = env()
  local head = Look.clean(sample(Look))
  head.tattoos = { { collection = 'mpbeach_overlays', name = 'MP_Bea_M_Back_000', zone = 'ZONE_TORSO' } }
  local w = Look.toWhip(head, { model = 'mp_m_freemode_01', hairFade = { collection = 'c', overlay = 'f' } })
  H.eq({ w.tattoos, w.hairFade.overlay }, { { { collection = 'mpbeach_overlays', overlay = 'MP_Bea_M_Back_000' } }, 'f' })
  H.eq(Look.fromWhip(w).tattoos, { { collection = 'mpbeach_overlays', name = 'MP_Bea_M_Back_000', zone = '' } })
  local from, to = Look.clean(sample(Look)), Look.clean(sample(Look))
  from.tattoos, to.tattoos = {}, head.tattoos
  to.hair.color = 9
  H.eq(Look.changed('tattoo', from, to), { 'tattoos' })
  H.eq(Look.changed('tattoo', to, to), {})
  local out = Look.take('tattoo', from, to)
  H.eq({ out.tattoos, out.hair.color }, { head.tattoos, from.hair.color })
end)

H.test('look: a hair fade is read from illenium and WHIP, written back to both, and priced by the barber', function()
  local Look = env()
  local skin = sample(Look)
  skin.model = 'mp_m_freemode_01'
  skin.tattoos = { ZONE_HAIR = { { collection = 'mphipster_overlays', hashMale = 'FM_Hip_M_Hair_000_a', hashFemale = 'FM_Hip_F_Hair_000_a' } } }
  H.eq(Look.clean(skin).fade, { collection = 'mphipster_overlays', name = 'FM_Hip_M_Hair_000_a' })
  local head = Look.clean(sample(Look))
  H.eq(head.fade, nil)
  head.fade = { collection = 'multiplayer_overlays', name = 'FM_M_Hair_001_a' }
  local out = Look.merge(skin, head)
  H.eq(out.tattoos.ZONE_HAIR[1].hashMale, 'FM_M_Hair_001_a')
  head.fade = false
  H.eq(Look.merge(skin, head).tattoos.ZONE_HAIR, {})
  local w = Look.toWhip(Look.clean({ headBlend = {}, faceFeatures = {}, headOverlays = {}, hair = {}, fade = { collection = 'c', name = 'F_Hair_1' } }), { hairFade = { collection = 'x', overlay = 'y' } })
  H.eq({ w.hairFade, Look.fromWhip(w).fade }, { { collection = 'c', overlay = 'F_Hair_1' }, { collection = 'c', name = 'F_Hair_1' } })
  H.eq({ Look.toWhip(Look.clean({ headBlend = {}, faceFeatures = {}, headOverlays = {}, hair = {}, fade = false }), { hairFade = { collection = 'x', overlay = 'y' } }).hairFade, Look.fromWhip({}).fade }, { nil, false })
  local from, to = Look.clean(sample(Look)), Look.clean(sample(Look))
  from.fade, to.fade = false, { collection = 'c', name = 'F_Hair_1' }
  H.eq(Look.changed('barber', from, to), { 'fade' })
  from.fade = nil
  to.fade = false
  H.eq(Look.changed('barber', from, to), {})
  H.eq(Look.take('barber', Look.clean(sample(Look)), Look.clean({ headBlend = {}, faceFeatures = {}, headOverlays = {}, hair = {}, fade = { collection = 'c', name = 'F_Hair_1' } })).fade.name, 'F_Hair_1')
  H.eq({ Look.isFade({ zone = 'ZONE_HEAD', name = 'FM_M_Hair_001_a' }), Look.isFade({ zone = 'ZONE_HEAD', name = 'FM_Hair_Fuzz' }), Look.isFade({ zone = 'ZONE_HEAD', name = 'MP_Skull' }), Look.isFade({ zone = 'ZONE_TORSO', name = 'X_Hair_1' }) }, { true, true, false, false })
end)
