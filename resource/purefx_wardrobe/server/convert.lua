Convert = {}

local MALE, FEMALE = 'mp_m_freemode_01', 'mp_f_freemode_01'
local MODEL = { ['1885233650'] = MALE, ['2627665880'] = FEMALE, ['-1667301416'] = FEMALE }

local QB_FEATURES = { 'nose_0', 'nose_1', 'nose_2', 'nose_3', 'nose_4', 'nose_5', 'eyebrown_high', 'eyebrown_forward', 'cheek_1', 'cheek_2', 'cheek_3',
  'eye_opening', 'lips_thickness', 'jaw_bone_width', 'jaw_bone_back_lenght', 'chimp_bone_lowering', 'chimp_bone_lenght', 'chimp_bone_width', 'chimp_hole', 'neck_thikness' }
local QB_OVERLAYS = { eyebrows = 'eyebrows', beard = 'beard', blush = 'blush', lipstick = 'lipstick', makeUp = 'makeup', ageing = 'ageing' }
local QB_COMPONENTS = { [1] = 'mask', [3] = 'arms', [4] = 'pants', [5] = 'bag', [6] = 'shoes', [7] = 'accessory', [8] = 't-shirt', [9] = 'vest', [10] = 'decals', [11] = 'torso2', [2] = 'hair' }
local QB_PROPS = { [0] = 'hat', [1] = 'glass', [2] = 'ear', [6] = 'watch', [7] = 'bracelet' }

local ESX_FEATURES = { noseWidth = 'nose_1', nosePeakHigh = 'nose_2', nosePeakSize = 'nose_3', noseBoneHigh = 'nose_4', nosePeakLowering = 'nose_5', noseBoneTwist = 'nose_6',
  eyeBrownHigh = 'eyebrows_5', eyeBrownForward = 'eyebrows_6', cheeksBoneHigh = 'cheeks_1', cheeksBoneWidth = 'cheeks_2', cheeksWidth = 'cheeks_3', eyesOpening = 'eye_squint',
  lipsThickness = 'lip_thickness', jawBoneWidth = 'jaw_1', jawBoneBackSize = 'jaw_2', chinBoneLowering = 'chin_1', chinBoneLenght = 'chin_2', chinBoneSize = 'chin_3',
  chinHole = 'chin_4', neckThickness = 'neck_thickness' }
local ESX_OVERLAYS = { complexion = { 'complexion' }, lipstick = { 'lipstick', true }, eyebrows = { 'eyebrows', true }, beard = { 'beard', true }, blush = { 'blush', true },
  ageing = { 'age' }, blemishes = { 'blemishes' }, chestHair = { 'chest', true }, bodyBlemishes = { 'bodyb', true }, moleAndFreckles = { 'moles' }, sunDamage = { 'sun' },
  makeUp = { 'makeup', true } }
local ESX_COMPONENTS = { [8] = 'tshirt', [11] = 'torso', [10] = 'decals', [4] = 'pants', [6] = 'shoes', [1] = 'mask', [9] = 'bproof', [7] = 'chain', [5] = 'bags' }
local ESX_PROPS = { [0] = 'helmet', [1] = 'glasses', [2] = 'ears', [6] = 'watches', [7] = 'bracelets' }
local PROP_IDS = { 0, 1, 2, 6, 7 }

local function n(v) return type(v) == 'number' and v or 0 end

local function item(t) return type(t) == 'table' and n(t.item) or -1 end

local function texture(t) return type(t) == 'table' and n(t.texture) or 0 end

local function overlay(style, opacity, color, second) return { style = style, opacity = opacity, color = color, secondColor = second } end

function Convert.kind(skin, model)
  if type(skin) ~= 'table' then return nil end
  if type(skin.headBlend) == 'table' then return 'illenium' end
  if type(skin.face) == 'table' and type(skin.hair) == 'table' and MODEL[tostring(model)] then return 'qb' end
  if type(skin.sex) == 'number' or type(skin.hair_1) == 'number' then return 'esx' end
  return nil
end

function Convert.qb(d, model)
  local face, face2, mix = d.face or {}, d.face2 or {}, d.facemix or {}
  local a = {
    model = MODEL[tostring(model)],
    headBlend = { shapeFirst = n(face.item), shapeSecond = n(face2.item), shapeThird = 0, skinFirst = n(face.texture), skinSecond = n(face2.texture), skinThird = 0,
      shapeMix = n(mix.shapeMix), skinMix = n(mix.skinMix), thirdMix = 0 },
    faceFeatures = {}, headOverlays = {}, components = {}, props = {},
    hair = { style = math.max(0, item(d.hair)), texture = 0, color = texture(d.hair), highlight = texture(d.hair) },
    eyeColor = item(d.eye_color) > 0 and item(d.eye_color) or 0,
  }
  for i, k in ipairs(Look.FEATURES) do a.faceFeatures[k] = n((d[QB_FEATURES[i]] or {}).item) / 10 end
  for k, from in pairs(QB_OVERLAYS) do
    local v = item(d[from])
    a.headOverlays[k] = v >= 0 and overlay(v, 1, texture(d[from]), 0) or overlay(0, 0, 0, 0)
  end
  local moles = item(d.moles)
  a.headOverlays.moleAndFreckles = moles > 0 and overlay(moles, texture(d.moles) / 10, 0, 0) or overlay(0, 0, 0, 0)
  for c = 0, 11 do
    local from = QB_COMPONENTS[c]
    a.components[c + 1] = { component_id = c, drawable = from and math.max(0, item(d[from])) or 0, texture = from and c ~= 2 and texture(d[from]) or 0 }
  end
  for i, p in ipairs(PROP_IDS) do
    local v = item(d[QB_PROPS[p]])
    a.props[i] = { prop_id = p, drawable = v > 0 and v or -1, texture = v > 0 and texture(d[QB_PROPS[p]]) or 0 }
  end
  return a
end

function Convert.esx(d)
  local a = {
    model = d.sex == 1 and FEMALE or MALE,
    headBlend = { shapeFirst = n(d.mom), shapeSecond = n(d.dad), shapeThird = 0, skinFirst = n(d.mom), skinSecond = n(d.dad), skinThird = 0,
      shapeMix = n(d.face_md_weight) / 100, skinMix = n(d.skin_md_weight) / 100, thirdMix = 0 },
    faceFeatures = {}, headOverlays = {}, components = {}, props = {},
    hair = { style = n(d.hair_1), texture = n(d.hair_2), color = n(d.hair_color_1), highlight = n(d.hair_color_2) },
    eyeColor = n(d.eye_color),
  }
  for k, from in pairs(ESX_FEATURES) do a.faceFeatures[k] = n(d[from]) / 10 end
  for k, x in pairs(ESX_OVERLAYS) do
    local p = x[1]
    a.headOverlays[k] = overlay(n(d[p .. '_1']), n(d[p .. '_2']) / 10, x[2] and n(d[p .. '_3']) or 0, x[2] and n(d[p .. '_4']) or 0)
  end
  for c = 0, 11 do
    local from = ESX_COMPONENTS[c]
    local drawable, tex = 0, 0
    if from then drawable, tex = n(d[from .. '_1']), n(d[from .. '_2']) end
    if c == 3 then drawable, tex = n(d.arms), n(d.arms_2) end
    if c == 2 then drawable, tex = n(d.hair_1), n(d.hair_2) end
    a.components[c + 1] = { component_id = c, drawable = drawable, texture = tex }
  end
  for i, p in ipairs(PROP_IDS) do
    local v = d[ESX_PROPS[p] .. '_1']
    v = type(v) == 'number' and v or -1
    a.props[i] = { prop_id = p, drawable = v, texture = v >= 0 and n(d[ESX_PROPS[p] .. '_2']) or 0 }
  end
  return a
end
