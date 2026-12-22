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
    { key = 'fade', fade = true },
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
  tattoo = {
    { key = 'tattoos', tattoos = true },
  },
}

Look.PRICES = { tattoo = { 'percent', 'remove' } }

function Look.priceKeys(kind)
  if Look.PRICES[kind] then return Look.PRICES[kind] end
  local out = {}
  for i, s in ipairs(Look.SHOPS[kind]) do out[i] = s.key end
  return out
end

Look.ZONES = { 'ZONE_TORSO', 'ZONE_HEAD', 'ZONE_LEFT_ARM', 'ZONE_RIGHT_ARM', 'ZONE_LEFT_LEG', 'ZONE_RIGHT_LEG' }
Look.MAX_TATTOOS = 200

local ZONE = {}
for _, z in ipairs(Look.ZONES) do ZONE[z] = true end

local WHIP_OVERLAY = { makeUp = 'makeup', moleAndFreckles = 'moles' }

local function validId(v) return type(v) == 'string' and #v <= 64 and v:match('^[%w_]+$') ~= nil end

function Look.tattooKey(t) return (t.collection .. '|' .. t.name):lower() end

function Look.isFade(t)
  local n = t.zone == 'ZONE_HEAD' and type(t.name) == 'string' and t.name:lower()
  return n and (n:find('_hair_', 1, true) ~= nil or n:find('hair_fuzz', 1, true) ~= nil) or false
end

local function fadeOf(v, tattoos, model)
  if v == false then return false end
  if type(v) == 'table' and validId(v.collection) and validId(v.name) then return { collection = v.collection, name = v.name } end
  local hair = type(tattoos) == 'table' and type(tattoos.ZONE_HAIR) == 'table' and tattoos.ZONE_HAIR
  if not hair then return nil end
  local x = hair[1]
  if type(x) ~= 'table' then return false end
  local name = model == 'mp_f_freemode_01' and x.hashFemale or x.hashMale
  return validId(x.collection) and validId(name) and { collection = x.collection, name = name } or false
end

local function fromZones(t, model)
  local list, female = {}, model == 'mp_f_freemode_01'
  for _, z in ipairs(Look.ZONES) do
    for _, x in ipairs(type(t[z]) == 'table' and t[z] or {}) do
      if type(x) == 'table' then list[#list + 1] = { collection = x.collection, name = female and x.hashFemale or x.hashMale, zone = z } end
    end
  end
  return list
end

function Look.tattoos(t, model)
  if type(t) ~= 'table' then return nil end
  local list = (t[1] == nil and next(t) ~= nil) and fromZones(t, model) or t
  local out, seen = {}, {}
  for _, x in ipairs(list) do
    if #out >= Look.MAX_TATTOOS then break end
    if type(x) == 'table' and validId(x.collection) and validId(x.name) then
      local key = Look.tattooKey(x)
      if not seen[key] then
        seen[key] = true
        out[#out + 1] = { collection = x.collection, name = x.name, zone = ZONE[x.zone] and x.zone or '' }
      end
    end
  end
  return out
end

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
  out.tattoos = Look.tattoos(head.tattoos, head.model)
  out.fade = fadeOf(head.fade, head.tattoos, head.model)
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
  if head.fade ~= nil then w.hairFade = head.fade and { collection = head.fade.collection, overlay = head.fade.name } or nil end
  if head.tattoos then
    w.tattoos = {}
    for i, t in ipairs(head.tattoos) do w.tattoos[i] = { collection = t.collection, overlay = t.name } end
  end
  return w
end

function Look.fromWhip(w)
  if type(w) ~= 'table' then return nil end
  local hb, ff, ov = w.headBlend or {}, w.faceFeatures or {}, w.overlays or {}
  local head = {
    headBlend = { shapeFirst = hb.mom, shapeSecond = hb.dad, shapeThird = hb.grandparent, skinFirst = hb.mom, skinSecond = hb.dad, skinThird = hb.grandparent,
      shapeMix = hb.faceWeight or 0.5, skinMix = hb.skinWeight or 0.5, thirdMix = hb.thirdWeight or 0.0 },
    faceFeatures = {}, headOverlays = {}, hair = w.hair or {}, eyeColor = w.eyeColor,
    fade = type(w.hairFade) == 'table' and { collection = w.hairFade.collection, name = w.hairFade.overlay } or false,
  }
  if type(w.tattoos) == 'table' then
    head.tattoos = {}
    for i, t in ipairs(w.tattoos) do head.tattoos[i] = type(t) == 'table' and { collection = t.collection, name = t.overlay } or false end
  end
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

local function sameTattoos(a, b)
  a, b = a or {}, b or {}
  if #a ~= #b then return false end
  local had = {}
  for _, t in ipairs(a) do had[Look.tattooKey(t)] = true end
  for _, t in ipairs(b) do
    if not had[Look.tattooKey(t)] then return false end
  end
  return true
end

local function fadeKey(f) return f and Look.tattooKey(f) or '' end

local function hairColl(h) return h.coll and (h.coll == '' and 'base' or h.coll:lower()) end

local function hairSame(s, a, b)
  if s.also and a.coll and b.coll then return hairColl(a) == hairColl(b) and a.li == b.li and a.texture == b.texture end
  for _, k in ipairs(s.hair or {}) do
    if a[k] ~= b[k] then return false end
  end
  return true
end

local function serviceSame(s, from, to)
  if s.fade and fadeKey(from.fade) ~= fadeKey(to.fade) then return false end
  if s.tattoos and not sameTattoos(from.tattoos, to.tattoos) then return false end
  if not hairSame(s, from.hair, to.hair) then return false end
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
    if not hairSame(s, from.hair, to.hair) then
      for _, k in ipairs(s.hair) do out.hair[k] = to.hair[k] end
      for _, k in ipairs(s.also or {}) do out.hair[k] = to.hair[k] end
    end
    for _, k in ipairs(s.overlays or {}) do
      local o = to.headOverlays[k]
      out.headOverlays[k] = { style = o.style, opacity = o.opacity, color = o.color, secondColor = o.secondColor }
    end
    for _, k in ipairs(s.features or {}) do out.faceFeatures[k] = to.faceFeatures[k] end
    if s.eyes then out.eyeColor = to.eyeColor end
    if s.tattoos then out.tattoos = Look.clean(to).tattoos or {} end
    if s.fade then out.fade = to.fade or false end
  end
  return out
end

local function zoneEntry(t, z) return { collection = t.collection, name = t.name, label = t.name, hashMale = t.name, hashFemale = t.name, zone = z, opacity = 0.1 } end

function Look.merge(skin, head)
  local out = {}
  for k, v in pairs(type(skin) == 'table' and skin or {}) do out[k] = v end
  out.headBlend, out.faceFeatures, out.headOverlays, out.eyeColor = head.headBlend, head.faceFeatures, head.headOverlays, head.eyeColor
  local hair = {}
  for k, v in pairs(type(out.hair) == 'table' and out.hair or {}) do hair[k] = v end
  for k, v in pairs(head.hair) do hair[k] = v end
  out.hair = hair
  if head.tattoos then out.tattoos = Look.tattooZones(head.tattoos, out.tattoos) end
  if head.fade ~= nil then
    local zones = {}
    for k, v in pairs(type(out.tattoos) == 'table' and out.tattoos or {}) do zones[k] = v end
    zones.ZONE_HAIR = head.fade and { zoneEntry(head.fade, 'ZONE_HAIR') } or {}
    out.tattoos = zones
  end
  return out
end

function Look.tattooZones(list, old)
  old = type(old) == 'table' and old or {}
  local zones = { ZONE_HAIR = old.ZONE_HAIR }
  for _, t in ipairs(list) do
    local z = t.zone ~= '' and t.zone or 'ZONE_TORSO'
    zones[z] = zones[z] or {}
    table.insert(zones[z], zoneEntry(t, z))
  end
  return zones
end
