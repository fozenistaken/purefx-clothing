local H = require('harness')

local function env()
  local e = H.new({ side = 'server' })
  e.load('shared/look.lua')
  e.load('server/convert.lua')
  return e
end

local function qbSkin()
  local s = { face = { item = 21, texture = 3 }, face2 = { item = 4, texture = 7 }, facemix = { shapeMix = 0.6, skinMix = 0.2 },
    hair = { item = 12, texture = 5 }, eyebrows = { item = 3, texture = 1 }, beard = { item = -1, texture = 0 }, blush = { item = 0, texture = 0 },
    lipstick = { item = 2, texture = 6 }, makeup = { item = 1, texture = 2 }, ageing = { item = -1, texture = 0 }, moles = { item = 4, texture = 5 },
    eye_color = { item = 9, texture = 0 }, pants = { item = 25, texture = 1 }, arms = { item = 4, texture = 0 }, ['t-shirt'] = { item = 15, texture = 0 },
    vest = { item = 0, texture = 0 }, torso2 = { item = 55, texture = 2 }, shoes = { item = 10, texture = 0 }, mask = { item = 0, texture = 0 },
    decals = { item = 0, texture = 0 }, accessory = { item = 0, texture = 0 }, bag = { item = 0, texture = 0 }, hat = { item = 7, texture = 1 },
    glass = { item = -1, texture = 0 }, ear = { item = 0, texture = 0 }, watch = { item = 2, texture = 0 }, bracelet = { item = -1, texture = 0 },
    nose_0 = { item = 5 }, chimp_hole = { item = -3 }, neck_thikness = { item = 10 } }
  return s
end

local function byId(list, key, id)
  for _, x in ipairs(list) do if x[key] == id then return x end end
end

H.test('convert: a qb-clothing row becomes the illenium look, features in tenths, none for -1 and 0 props', function()
  local e = env()
  local a = e.Convert.qb(qbSkin(), '1885233650')
  H.eq(a.model, 'mp_m_freemode_01')
  H.eq(a.headBlend, { shapeFirst = 21, shapeSecond = 4, shapeThird = 0, skinFirst = 3, skinSecond = 7, skinThird = 0, shapeMix = 0.6, skinMix = 0.2, thirdMix = 0 })
  H.eq({ a.faceFeatures.noseWidth, a.faceFeatures.chinHole, a.faceFeatures.neckThickness, a.faceFeatures.cheeksWidth }, { 0.5, -0.3, 1.0, 0.0 })
  H.eq(a.hair, { style = 12, texture = 0, color = 5, highlight = 5 })
  H.eq({ a.headOverlays.eyebrows, a.headOverlays.beard.opacity, a.headOverlays.makeUp.style, a.headOverlays.moleAndFreckles.opacity }, { { style = 3, opacity = 1, color = 1, secondColor = 0 }, 0, 1, 0.5 })
  H.eq({ a.eyeColor, #a.components, #a.props }, { 9, 12, 5 })
  H.eq({ byId(a.components, 'component_id', 11).drawable, byId(a.components, 'component_id', 11).texture, byId(a.components, 'component_id', 2).drawable }, { 55, 2, 12 })
  H.eq({ byId(a.props, 'prop_id', 0).drawable, byId(a.props, 'prop_id', 1).drawable, byId(a.props, 'prop_id', 2).drawable, byId(a.props, 'prop_id', 6).drawable }, { 7, -1, -1, 2 })
  H.eq(e.Convert.qb(qbSkin(), '-1667301416').model, 'mp_f_freemode_01')
  local old = qbSkin()
  old.face2, old.facemix = nil, nil
  H.eq(e.Convert.qb(old, '1885233650').headBlend.shapeMix, 0)
end)

H.test('convert: an old esx_skin table becomes the illenium look with the skinchanger slots', function()
  local e = env()
  local a = e.Convert.esx({ sex = 1, mom = 21, dad = 5, face_md_weight = 70, skin_md_weight = 30, nose_1 = 4, chin_2 = -10, eye_squint = 2, eye_color = 3,
    hair_1 = 11, hair_2 = 1, hair_color_1 = 6, hair_color_2 = 8, beard_1 = 2, beard_2 = 10, beard_3 = 4, tshirt_1 = 15, tshirt_2 = 0, torso_1 = 40, torso_2 = 2,
    helmet_1 = -1, glasses_1 = 5, glasses_2 = 1, arms = 3 })
  H.eq(a.model, 'mp_f_freemode_01')
  H.eq({ a.headBlend.shapeFirst, a.headBlend.shapeSecond, a.headBlend.skinFirst, a.headBlend.shapeMix, a.headBlend.skinMix }, { 21, 5, 21, 0.7, 0.3 })
  H.eq({ a.faceFeatures.noseWidth, a.faceFeatures.chinBoneLenght, a.faceFeatures.eyesOpening }, { 0.4, -1.0, 0.2 })
  H.eq({ a.hair, a.eyeColor }, { { style = 11, texture = 1, color = 6, highlight = 8 }, 3 })
  H.eq(a.headOverlays.beard, { style = 2, opacity = 1.0, color = 4, secondColor = 0 })
  H.eq({ byId(a.components, 'component_id', 8).drawable, byId(a.components, 'component_id', 11).texture, byId(a.components, 'component_id', 3).drawable }, { 15, 2, 3 })
  H.eq({ byId(a.props, 'prop_id', 0).drawable, byId(a.props, 'prop_id', 1).drawable, byId(a.props, 'prop_id', 1).texture }, { -1, 5, 1 })
  H.eq(e.Convert.esx({ sex = 0 }).model, 'mp_m_freemode_01')
end)

H.test('convert: the kind of a stored look is told apart, and every converted look passes Look.clean', function()
  local e = env()
  H.eq(e.Convert.kind({ headBlend = {}, components = {} }, 'mp_m_freemode_01'), 'illenium')
  H.eq(e.Convert.kind(qbSkin(), '1885233650'), 'qb')
  H.eq(e.Convert.kind({ sex = 0, hair_1 = 2 }), 'esx')
  H.eq({ e.Convert.kind({}), e.Convert.kind('x'), e.Convert.kind(nil) }, { nil, nil, nil })
  H.ok(e.Look.clean(e.Convert.qb(qbSkin(), '1885233650')))
  H.ok(e.Look.clean(e.Convert.esx({ sex = 0, hair_1 = 2 })))
end)
