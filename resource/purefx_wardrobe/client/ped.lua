Ped = { COMPS = { 1, 3, 4, 5, 6, 7, 8, 9, 10, 11 }, PROPS = { 0, 1, 2, 6, 7 } }

local RES = GetCurrentResourceName()
local MODEL_WAIT = 5000
local catalogue, fadeBy, currentFade
local asked = 0

function Ped.setModel(model)
  asked = asked + 1
  local mine = asked
  local hash = type(model) == 'string' and joaat(model) or model
  if type(hash) ~= 'number' or GetEntityModel(PlayerPedId()) == hash or not IsModelInCdimage(hash) then return PlayerPedId() end
  RequestModel(hash)
  local stop = GetGameTimer() + MODEL_WAIT
  while mine == asked and not HasModelLoaded(hash) and GetGameTimer() < stop do Wait(0) end
  if mine == asked and HasModelLoaded(hash) then
    SetPlayerModel(PlayerId(), hash)
    SetModelAsNoLongerNeeded(hash)
    SetPedDefaultComponentVariation(PlayerPedId())
  end
  return PlayerPedId()
end

local spelled = {}

function Ped.realColl(p, coll)
  if coll == nil or coll == '' or coll == 'base' then return '' end
  local model = GetEntityModel(p)
  if not spelled[model] then
    spelled[model] = {}
    for i = 0, GetPedCollectionsCount(p) - 1 do
      local n = GetPedCollectionName(p, i) or ''
      spelled[model][n:lower()] = n
    end
  end
  return spelled[model][coll:lower()] or coll
end

function Ped.gender(p)
  local m = GetEntityModel(p)
  if m == `mp_f_freemode_01` then return 'f' end
  if m == `mp_m_freemode_01` then return 'm' end
  return nil
end

function Ped.setComp(p, comp, coll, li, tex)
  if coll == '' then SetPedComponentVariation(p, comp, li, tex or 0, 0)
  else SetPedCollectionComponentVariation(p, comp, coll, li, tex or 0, 0) end
end

function Ped.setProp(p, anchor, coll, li, tex)
  if li == nil or li < 0 then ClearPedProp(p, anchor) return end
  if coll == '' then SetPedPropIndex(p, anchor, li, tex or 0, true)
  else SetPedCollectionPropIndex(p, anchor, coll, li, tex or 0, true) end
end

function Ped.setPiece(p, def, coll, li, tex)
  if def.prop then SetPedCollectionPropIndex(p, def.prop, coll, li, tex or 0, true)
  else SetPedCollectionComponentVariation(p, def.comp, coll, li, tex or 0, 0) end
end

function Ped.getComp(p, comp)
  return GetPedDrawableVariationCollectionName(p, comp) or '', GetPedDrawableVariationCollectionLocalIndex(p, comp), GetPedTextureVariation(p, comp)
end

function Ped.getProp(p, anchor)
  if GetPedPropIndex(p, anchor) < 0 then return '', -1, 0 end
  return GetPedPropCollectionName(p, anchor) or '', GetPedPropCollectionLocalIndex(p, anchor), GetPedPropTextureIndex(p, anchor)
end

function Ped.components(p)
  local out = {}
  for c = 0, 11 do out[c + 1] = { component_id = c, drawable = GetPedDrawableVariation(p, c), texture = GetPedTextureVariation(p, c) } end
  return out
end

function Ped.props(p)
  local out = {}
  for i, a in ipairs(Ped.PROPS) do out[i] = { prop_id = a, drawable = GetPedPropIndex(p, a), texture = GetPedPropTextureIndex(p, a) } end
  return out
end

function Ped.look()
  local p, out = PlayerPedId(), {}
  for _, c in ipairs(Ped.COMPS) do out[tostring(c)] = { Ped.getComp(p, c) } end
  for _, a in ipairs(Ped.PROPS) do out['p' .. a] = { Ped.getProp(p, a) } end
  return out
end

local function headBlend(p)
  local int, float = Citizen.PointerValueIntInitialized, Citizen.PointerValueFloatInitialized
  local a, b, c, d, e, f, shapeMix, skinMix, thirdMix = Citizen.InvokeNative(0x2746BD9D88C5C5D0, p, int(0), int(0), int(0), int(0), int(0), int(0), float(0), float(0), float(0))
  return { shapeFirst = a, shapeSecond = b, shapeThird = c, skinFirst = d, skinSecond = e, skinThird = f, shapeMix = shapeMix, skinMix = skinMix, thirdMix = thirdMix }
end

function Ped.getHead(p)
  p = p or PlayerPedId()
  local head = { headBlend = headBlend(p), faceFeatures = {}, headOverlays = {}, eyeColor = GetPedEyeColor(p) }
  for i, k in ipairs(Look.FEATURES) do head.faceFeatures[k] = GetPedFaceFeature(p, i - 1) end
  for i, k in ipairs(Look.OVERLAYS) do
    local _, style, _, color, second, opacity = GetPedHeadOverlayData(p, i - 1)
    head.headOverlays[k] = style == 255 and { style = 0, opacity = 0, color = color, secondColor = second } or { style = style, opacity = opacity, color = color, secondColor = second }
  end
  local real = p == PlayerPedId() and Hair and Hair.real()
  local coll, li, tex = Ped.getComp(p, 2)
  local style = GetPedDrawableVariation(p, 2)
  if real then coll, li, tex, style = real.coll, real.li, real.tex, real.style end
  head.hair = { style = style, texture = tex, color = GetPedHairColor(p), highlight = GetPedHairHighlightColor(p), coll = coll, li = li }
  head.fade = currentFade(p)
  return Look.clean(head)
end

local function waitBlend(p)
  local stop = GetGameTimer() + 500
  while not HasPedHeadBlendFinished(p) and GetGameTimer() < stop do Wait(0) end
end

function Ped.setHead(p, head, blendOnly, now)
  local hb = head.headBlend
  SetPedHeadBlendData(p, hb.shapeFirst, hb.shapeSecond, hb.shapeThird, hb.skinFirst, hb.skinSecond, hb.skinThird, hb.shapeMix + 0.0, hb.skinMix + 0.0, hb.thirdMix + 0.0, false)
  if not now then waitBlend(p) end
  if blendOnly then return end
  for i, k in ipairs(Look.FEATURES) do SetPedFaceFeature(p, i - 1, head.faceFeatures[k] + 0.0) end
  for i, k in ipairs(Look.OVERLAYS) do
    local o = head.headOverlays[k]
    if o.opacity > 0 then
      SetPedHeadOverlay(p, i - 1, o.style, o.opacity + 0.0)
      if Look.COLOUR_TYPE[k] then SetPedHeadOverlayColor(p, i - 1, Look.COLOUR_TYPE[k], o.color, o.secondColor) end
    else
      SetPedHeadOverlay(p, i - 1, 255, 0.0)
    end
  end
  local h = head.hair
  if h.coll then Ped.setComp(p, 2, Ped.realColl(p, h.coll), h.li, h.texture)
  else SetPedComponentVariation(p, 2, h.style, h.texture, 0) end
  SetPedHairColor(p, h.color, h.highlight)
  SetPedEyeColor(p, head.eyeColor)
  if head.tattoos then Ped.setTattoos(p, head.tattoos) end
  if head.fade ~= nil then Ped.setFade(p, head.fade) end
end

local shown = {}

local function pair(c, o) return ('%d:%d'):format(c & 0xFFFFFFFF, o & 0xFFFFFFFF) end

function Ped.catalogue()
  if not catalogue then
    local ok, d = pcall(json.decode, LoadResourceFile(RES, 'data/tattoos.json') or '')
    catalogue = ok and type(d) == 'table' and type(d.tattoos) == 'table' and d.tattoos or {}
  end
  return catalogue
end

local function fades()
  if not fadeBy then
    fadeBy = {}
    for _, t in ipairs(Ped.catalogue()) do
      if t.type == 'tattoo' and Look.isFade(t) then fadeBy[pair(joaat(t.collection), joaat(t.name))] = t end
    end
  end
  return fadeBy
end

function Ped.fades(g)
  local out = {}
  for _, t in ipairs(Ped.catalogue()) do
    if t.type == 'tattoo' and Look.isFade(t) and (t.gender == '' or t.gender == g) then out[#out + 1] = { c = t.collection, n = t.name } end
  end
  return out
end

currentFade = function(p)
  local all = fades()
  if p ~= PlayerPedId() or next(all) == nil then return nil end
  for _, d in ipairs(GetPedDecorations(p) or {}) do
    local t = all[pair(d[1], d[2])]
    if t then return { collection = t.collection, name = t.name } end
  end
  return false
end

function Ped.setFade(p, fade)
  local all, keep = fades(), {}
  for _, d in ipairs(p == PlayerPedId() and GetPedDecorations(p) or {}) do
    if not all[pair(d[1], d[2])] then keep[#keep + 1] = d end
  end
  ClearPedDecorationsLeaveScars(p)
  if fade then AddPedDecorationFromHashes(p, joaat(fade.collection), joaat(fade.name)) end
  for _, d in ipairs(keep) do AddPedDecorationFromHashes(p, d[1], d[2]) end
end

function Ped.knowTattoos(p, list) shown[p] = list end

function Ped.tattoos(p) return shown[p] or {} end

function Ped.setTattoos(p, list)
  local drop, keep = {}, {}
  for _, l in ipairs({ shown[p] or {}, list }) do
    for _, t in ipairs(l) do drop[pair(joaat(t.collection), joaat(t.name))] = true end
  end
  for _, d in ipairs(p == PlayerPedId() and GetPedDecorations(p) or {}) do
    if not drop[pair(d[1], d[2])] then keep[#keep + 1] = d end
  end
  ClearPedDecorationsLeaveScars(p)
  for _, d in ipairs(keep) do AddPedDecorationFromHashes(p, d[1], d[2]) end
  for _, t in ipairs(list) do AddPedDecorationFromHashes(p, joaat(t.collection), joaat(t.name)) end
  shown[p] = list
end

local function rgb(fn, i)
  local r, g, b = fn(i)
  return ('#%02x%02x%02x'):format(r, g, b)
end

function Ped.headChoices(p)
  local out = { hair = {}, overlays = {}, hairRgb = {}, makeupRgb = {}, fades = Ped.fades(Ped.gender(p)) }
  for i = 0, GetPedCollectionsCount(p) - 1 do
    local coll = GetPedCollectionName(p, i) or ''
    for li = 0, GetNumberOfPedCollectionDrawableVariations(p, 2, coll) - 1 do
      out.hair[#out.hair + 1] = { coll = coll == '' and 'base' or coll, li = li, textures = GetNumberOfPedCollectionTextureVariations(p, 2, coll, li) }
    end
  end
  for i, k in ipairs(Look.OVERLAYS) do out.overlays[k] = GetPedHeadOverlayNum(i - 1) end
  for i = 0, Look.COLOURS do
    out.hairRgb[i + 1] = rgb(GetPedHairRgbColor, i)
    out.makeupRgb[i + 1] = rgb(GetPedMakeupRgbColor, i)
  end
  return out
end

function Ped.putLook(look, ped)
  local p = ped or PlayerPedId()
  for part, v in pairs(look) do
    local coll = Ped.realColl(p, v[1])
    local anchor = part:match('^p(%d+)$')
    if anchor then Ped.setProp(p, tonumber(anchor), coll, v[2], v[3]) else Ped.setComp(p, tonumber(part), coll, v[2], v[3]) end
  end
end
