Look = {}

Look.FEATURES = { 'noseWidth', 'nosePeakHigh', 'nosePeakSize', 'noseBoneHigh', 'nosePeakLowering', 'noseBoneTwist', 'eyeBrownHigh', 'eyeBrownForward',
  'cheeksBoneHigh', 'cheeksBoneWidth', 'cheeksWidth', 'eyesOpening', 'lipsThickness', 'jawBoneWidth', 'jawBoneBackSize', 'chinBoneLowering', 'chinBoneLenght',
  'chinBoneSize', 'chinHole', 'neckThickness' }

Look.OVERLAYS = { 'blemishes', 'beard', 'eyebrows', 'ageing', 'makeUp', 'blush', 'complexion', 'sunDamage', 'lipstick', 'moleAndFreckles', 'chestHair', 'bodyBlemishes' }

Look.COLOUR_TYPE = { beard = 1, eyebrows = 1, chestHair = 1, makeUp = 2, blush = 2, lipstick = 2 }

Look.BLEND = { 'shapeFirst', 'shapeSecond', 'shapeThird', 'skinFirst', 'skinSecond', 'skinThird', 'shapeMix', 'skinMix', 'thirdMix' }

Look.PARENTS, Look.COLOURS, Look.EYES = 45, 63, 31

Look.SHOPS = {
  barber = {
    { key = 'hair', hair = { 'style', 'texture' }, also = { 'coll', 'li' } },
    { key = 'hairColour', hair = { 'color', 'highlight' } },
    { key = 'eyebrows', overlays = { 'eyebrows' } },
    { key = 'beard', overlays = { 'beard' } },
    { key = 'chestHair', overlays = { 'chestHair' } },
    { key = 'makeup', overlays = { 'makeUp', 'blush', 'lipstick' } },
  },
  surgeon = {
    { key = 'nose', features = { 'noseWidth', 'nosePeakHigh', 'nosePeakSize', 'noseBoneHigh', 'nosePeakLowering', 'noseBoneTwist' } },
    { key = 'eyebrows', features = { 'eyeBrownHigh', 'eyeBrownForward' } },
    { key = 'cheeks', features = { 'cheeksBoneHigh', 'cheeksBoneWidth', 'cheeksWidth' } },
    { key = 'eyes_mouth', features = { 'eyesOpening', 'lipsThickness' }, eyes = true },
    { key = 'jaw', features = { 'jawBoneWidth', 'jawBoneBackSize' } },
    { key = 'chin', features = { 'chinBoneLowering', 'chinBoneLenght', 'chinBoneSize', 'chinHole' } },
    { key = 'neck', features = { 'neckThickness' } },
  },
}

local WHIP_OVERLAY = { makeUp = 'makeup', moleAndFreckles = 'moles' }

local function num(v, low, high, default)
  if type(v) ~= 'number' or v ~= v then return default end
  return math.max(low, math.min(high, v))
end

local function whole(v, low, high, default)
  v = num(v, low, high, nil)
  return v and math.floor(v) or default
end

local function hundredths(v) local r = math.floor(v * 100 + 0.5) / 100 return math.tointeger(r) or r end

local function mix(v) return hundredths(num(v, 0.0, 1.0, 0.0)) end

function Look.clean(head)
  if type(head) ~= 'table' then return nil, 'look' end
  local hb, ff, ov, hair = head.headBlend, head.faceFeatures, head.headOverlays, head.hair
  if type(hb) ~= 'table' or type(ff) ~= 'table' or type(ov) ~= 'table' or type(hair) ~= 'table' then return nil, 'look' end
  local out = { headBlend = {}, faceFeatures = {}, headOverlays = {}, hair = {} }
  for i = 1, 6 do
    local k = Look.BLEND[i]
    out.headBlend[k] = whole(hb[k], 0, Look.PARENTS, 0)
  end
  for i = 7, 9 do
    local k = Look.BLEND[i]
    out.headBlend[k] = mix(hb[k])
  end
  for _, k in ipairs(Look.FEATURES) do
    out.faceFeatures[k] = hundredths(num(ff[k], -1.0, 1.0, 0.0))
  end
  for _, k in ipairs(Look.OVERLAYS) do
    local o = type(ov[k]) == 'table' and ov[k] or {}
    out.headOverlays[k] = { style = whole(o.style, 0, 254, 0), opacity = mix(o.opacity), color = whole(o.color, 0, Look.COLOURS, 0), secondColor = whole(o.secondColor, 0, Look.COLOURS, 0) }
  end
  out.hair = { style = whole(hair.style, 0, 4095, 0), texture = whole(hair.texture, 0, 127, 0), color = whole(hair.color, 0, Look.COLOURS, 0), highlight = whole(hair.highlight, 0, Look.COLOURS, 0) }
  if type(hair.coll) == 'string' and #hair.coll <= 64 and hair.coll:match('^[%w_]*$') then
    out.hair.coll = hair.coll
    out.hair.li = whole(hair.li, 0, 4095, 0)
  end
  out.eyeColor = whole(head.eyeColor, 0, Look.EYES, 0)
  return out
end

function Look.toWhip(head, saved)
  local w = {}
  for k, v in pairs(saved or {}) do w[k] = v end
  local hb = head.headBlend
  w.headBlend = { mom = hb.shapeFirst, dad = hb.shapeSecond, grandparent = hb.shapeThird, faceWeight = hb.shapeMix, skinWeight = hb.skinMix, thirdWeight = hb.thirdMix }
  w.faceFeatures = {}
  for i, k in ipairs(Look.FEATURES) do w.faceFeatures[i] = head.faceFeatures[k] end
  w.overlays = {}
  for _, k in ipairs(Look.OVERLAYS) do
    local o, name = head.headOverlays[k], WHIP_OVERLAY[k] or k
    if k ~= 'bodyBlemishes' then
      w.overlays[name] = { type = o.opacity > 0 and o.style or 255, opacity = o.opacity, color = o.color, color2 = o.secondColor }
    end
  end
  w.hair = { style = head.hair.style, texture = head.hair.texture, color = head.hair.color, highlight = head.hair.highlight }
  w.eyeColor = head.eyeColor
  return w
end

function Look.fromWhip(w)
  if type(w) ~= 'table' then return nil end
  local hb, ff, ov = w.headBlend or {}, w.faceFeatures or {}, w.overlays or {}
  local head = {
    headBlend = { shapeFirst = hb.mom, shapeSecond = hb.dad, shapeThird = hb.grandparent, skinFirst = hb.mom, skinSecond = hb.dad, skinThird = hb.grandparent,
      shapeMix = hb.faceWeight or 0.5, skinMix = hb.skinWeight or 0.5, thirdMix = hb.thirdWeight or 0.0 },
    faceFeatures = {}, headOverlays = {}, hair = w.hair or {}, eyeColor = w.eyeColor,
  }
  for i, k in ipairs(Look.FEATURES) do head.faceFeatures[k] = ff[i] end
  for _, k in ipairs(Look.OVERLAYS) do
    local o = ov[WHIP_OVERLAY[k] or k]
    if type(o) == 'table' and o.type ~= 255 then
      head.headOverlays[k] = { style = o.type, opacity = o.opacity, color = o.color, secondColor = o.color2 }
    end
  end
  return Look.clean(head)
end

local function overlaySame(a, b)
  if a.opacity == 0 and b.opacity == 0 then return true end
  return a.style == b.style and a.opacity == b.opacity and a.color == b.color and a.secondColor == b.secondColor
end

local function serviceSame(s, from, to)
  for _, k in ipairs(s.hair or {}) do
    if from.hair[k] ~= to.hair[k] then return false end
  end
  for _, k in ipairs(s.overlays or {}) do
    if not overlaySame(from.headOverlays[k], to.headOverlays[k]) then return false end
  end
  for _, k in ipairs(s.features or {}) do
    if from.faceFeatures[k] ~= to.faceFeatures[k] then return false end
  end
  return not s.eyes or from.eyeColor == to.eyeColor
end

function Look.changed(kind, from, to)
  local out = {}
  for _, s in ipairs(Look.SHOPS[kind] or {}) do
    if not serviceSame(s, from, to) then out[#out + 1] = s.key end
  end
  return out
end

function Look.take(kind, from, to)
  local out = Look.clean(from)
  for _, s in ipairs(Look.SHOPS[kind] or {}) do
    for _, k in ipairs(s.hair or {}) do out.hair[k] = to.hair[k] end
    for _, k in ipairs(s.also or {}) do out.hair[k] = to.hair[k] end
    for _, k in ipairs(s.overlays or {}) do
      local o = to.headOverlays[k]
      out.headOverlays[k] = { style = o.style, opacity = o.opacity, color = o.color, secondColor = o.secondColor }
    end
    for _, k in ipairs(s.features or {}) do out.faceFeatures[k] = to.faceFeatures[k] end
    if s.eyes then out.eyeColor = to.eyeColor end
  end
  return out
end

function Look.merge(skin, head)
  local out = {}
  for k, v in pairs(type(skin) == 'table' and skin or {}) do out[k] = v end
  out.headBlend, out.faceFeatures, out.headOverlays, out.eyeColor = head.headBlend, head.faceFeatures, head.headOverlays, head.eyeColor
  local hair = {}
  for k, v in pairs(type(out.hair) == 'table' and out.hair or {}) do hair[k] = v end
  for k, v in pairs(head.hair) do hair[k] = v end
  out.hair = hair
  return out
end
