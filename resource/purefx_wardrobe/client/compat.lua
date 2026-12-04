local MODELS = { [`mp_m_freemode_01`] = 'mp_m_freemode_01', [`mp_f_freemode_01`] = 'mp_f_freemode_01' }
local PROPS = { 0, 1, 2, 6, 7 }
local QB = { mask = 1, arms = 3, pants = 4, bag = 5, shoes = 6, accessory = 7, ['t-shirt'] = 8, vest = 9, decals = 10, torso2 = 11, hat = 'p0', glass = 'p1', ear = 'p2' }
local MODEL_WAIT = 5000

local owned = {}

local function me(p) return p == PlayerPedId() end

local function components(p)
  local out = {}
  for c = 0, 11 do out[c + 1] = { component_id = c, drawable = GetPedDrawableVariation(p, c), texture = GetPedTextureVariation(p, c) } end
  return out
end

local function props(p)
  local out = {}
  for i, a in ipairs(PROPS) do out[i] = { prop_id = a, drawable = GetPedPropIndex(p, a), texture = GetPedPropTextureIndex(p, a) } end
  return out
end

local function hairOf(h) return { style = h.style, texture = h.texture, color = h.color, highlight = h.highlight } end

local function appearance(p)
  local h = Ped.getHead(p)
  return { model = MODELS[GetEntityModel(p)], components = components(p), props = props(p), headBlend = h.headBlend, faceFeatures = h.faceFeatures,
    headOverlays = h.headOverlays, hair = hairOf(h.hair), eyeColor = h.eyeColor, tattoos = Look.tattooZones(owned) }
end

local function asUniform(p)
  if me(p) then Dress.uniform(Ped.look()) end
end

local function putComponent(p, c)
  if type(c) ~= 'table' or type(c.component_id) ~= 'number' then return end
  if Ped.gender(p) and (c.component_id == 0 or c.component_id == 2) then return end
  SetPedComponentVariation(p, c.component_id, c.drawable or 0, c.texture or 0, 0)
end

local function putProp(p, x)
  if type(x) ~= 'table' or type(x.prop_id) ~= 'number' then return end
  if (x.drawable or -1) < 0 then ClearPedProp(p, x.prop_id) else SetPedPropIndex(p, x.prop_id, x.drawable, x.texture or 0, true) end
end

local function putClothes(p, list, many)
  for _, x in ipairs(type(list) == 'table' and list or {}) do many(p, x) end
end

local function putTattoos(p, list)
  if me(p) then owned = list end
  Ped.setTattoos(p, list)
end

local function putHead(p, head)
  local tattoos = head.tattoos
  head.tattoos = nil
  Ped.setHead(p, head)
  if tattoos then putTattoos(p, tattoos) end
end

local function headWith(p, part, data)
  local h = Ped.getHead(p)
  if part == 'hair' then h.hair = { style = data.style, texture = data.texture, color = data.color, highlight = data.highlight } else h[part] = data end
  return Look.clean(h)
end

local function setHeadPart(part)
  return function(p, data)
    local h = type(data) ~= 'nil' and headWith(p, part, data)
    if h then Ped.setHead(p, h) end
  end
end

local function setAppearance(p, a)
  if type(a) ~= 'table' then return end
  local head = a.headBlend and Look.clean(a)
  if head then putHead(p, head) end
  putClothes(p, a.components, putComponent)
  putClothes(p, a.props, putProp)
  asUniform(p)
end

local function setModel(model)
  local hash = type(model) == 'string' and joaat(model) or model
  if type(hash) ~= 'number' or GetEntityModel(PlayerPedId()) == hash or not IsModelInCdimage(hash) then return PlayerPedId() end
  RequestModel(hash)
  local stop = GetGameTimer() + MODEL_WAIT
  while not HasModelLoaded(hash) and GetGameTimer() < stop do Wait(0) end
  if HasModelLoaded(hash) then
    SetPlayerModel(PlayerId(), hash)
    SetModelAsNoLongerNeeded(hash)
  end
  return PlayerPedId()
end

local function reload()
  local info = Bridge.ui.call('lookGet')
  local head = type(info) == 'table' and Look.clean(info.head)
  if head then putHead(PlayerPedId(), head) end
  Dress.civil()
end

local function looksLike(skin) return type(skin) == 'table' and (type(skin.headBlend) == 'table' or type(skin.components) == 'table') end

local function qbOutfit(d)
  local data = type(d) == 'table' and (d.outfitData or d) or {}
  local p = PlayerPedId()
  for key, part in pairs(QB) do
    local v = data[key]
    if type(v) == 'table' and type(v.item) == 'number' then
      if type(part) == 'string' then putProp(p, { prop_id = tonumber(part:sub(2)), drawable = v.item, texture = v.texture })
      else putComponent(p, { component_id = part, drawable = v.item, texture = v.texture }) end
    end
  end
  asUniform(p)
end

local function customize(cb)
  return Creator.edit(false, function(saved)
    if cb then cb(saved and appearance(PlayerPedId()) or nil) end
  end)
end

local APPEARANCE = {
  getPedModel = function(p) return MODELS[GetEntityModel(p)] end,
  getPedComponents = components,
  getPedProps = props,
  getPedHeadBlend = function(p) return Ped.getHead(p).headBlend end,
  getPedFaceFeatures = function(p) return Ped.getHead(p).faceFeatures end,
  getPedHeadOverlays = function(p) return Ped.getHead(p).headOverlays end,
  getPedHair = function(p) return hairOf(Ped.getHead(p).hair) end,
  getPedAppearance = appearance,
  setPlayerModel = setModel,
  setPedHeadBlend = setHeadPart('headBlend'),
  setPedFaceFeatures = setHeadPart('faceFeatures'),
  setPedHeadOverlays = setHeadPart('headOverlays'),
  setPedHair = setHeadPart('hair'),
  setPedEyeColor = setHeadPart('eyeColor'),
  setPedComponent = function(p, c) putComponent(p, c) asUniform(p) end,
  setPedComponents = function(p, list) putClothes(p, list, putComponent) asUniform(p) end,
  setPedProp = function(p, x) putProp(p, x) asUniform(p) end,
  setPedProps = function(p, list) putClothes(p, list, putProp) asUniform(p) end,
  setPedTattoos = function(p, t) putTattoos(p, Look.tattoos(t, MODELS[GetEntityModel(p)]) or {}) end,
  setPedAppearance = setAppearance,
  setPlayerAppearance = function(a)
    if type(a) ~= 'table' then return end
    setAppearance(setModel(a.model), a)
  end,
  startPlayerCustomization = customize,
}

local FIVEM = { getPedTattoos = function() return Look.tattooZones(owned) end }
for name, fn in pairs(APPEARANCE) do FIVEM[name] = fn end

local EXPORTS = {
  ['illenium-appearance'] = APPEARANCE,
  ['fivem-appearance'] = FIVEM,
  skinchanger = {
    GetSkin = function() return appearance(PlayerPedId()) end,
    LoadSkin = function(skin) if looksLike(skin) then APPEARANCE.setPlayerAppearance(skin) end end,
    LoadClothes = function(_, clothes) if looksLike(clothes) then setAppearance(PlayerPedId(), clothes) end end,
  },
}

local EVENTS = {
  ['illenium-appearance'] = {
    ['illenium-appearance:client:reloadSkin'] = reload,
    ['illenium-appearance:client:openClothingShop'] = function() Screen.open() end,
    ['illenium-appearance:client:openClothingShopMenu'] = function() Screen.open() end,
    ['illenium-appearance:client:openOutfitMenu'] = function() Screen.open() end,
    ['illenium-appearance:client:OpenBarberShop'] = function() Shops.open('barber') end,
    ['illenium-appearance:client:OpenTattooShop'] = function() Shops.open('tattoo') end,
    ['illenium-appearance:client:OpenSurgeonShop'] = function() Shops.open('surgeon') end,
    ['illenium-appearance:client:loadJobOutfit'] = qbOutfit,
    ['illenium-appearance:client:changeOutfit'] = function(d) if looksLike(d) then setAppearance(PlayerPedId(), d) end end,
  },
  ['qb-clothing'] = {
    ['qb-clothing:client:openMenu'] = function() Screen.open() end,
    ['qb-clothing:client:openOutfitMenu'] = function() Screen.open() end,
    ['qb-clothing:client:loadOutfit'] = qbOutfit,
    ['qb-clothing:client:loadPlayerClothing'] = function(skin, ped) if looksLike(skin) then setAppearance(ped or PlayerPedId(), skin) end end,
    ['qb-clothes:loadPlayerSkin'] = reload,
    ['qb-clothes:loadSkin'] = reload,
    ['qb-clothes:client:CreateFirstCharacter'] = function() customize() end,
  },
  skinchanger = {
    ['skinchanger:getSkin'] = function(cb) if type(cb) == 'function' then cb(appearance(PlayerPedId())) end end,
    ['skinchanger:loadSkin'] = function(skin, cb)
      EXPORTS.skinchanger.LoadSkin(skin)
      if type(cb) == 'function' then cb() end
    end,
    ['skinchanger:loadSkin2'] = function(ped, skin, cb)
      if looksLike(skin) then setAppearance(ped, skin) end
      if type(cb) == 'function' then cb() end
    end,
    ['skinchanger:loadClothes'] = function(skin, clothes) EXPORTS.skinchanger.LoadClothes(skin, clothes) end,
  },
  esx_skin = {
    ['esx_skin:openSaveableMenu'] = function(submit, cancel)
      Creator.edit(false, function(saved)
        local fn = saved and submit or cancel
        if type(fn) == 'function' then fn() end
      end)
    end,
  },
}

Bridge.onReady(function()
  if not Config.Compat or Bridge.names.creator ~= 'purefx' then return end
  for res, list in pairs(EXPORTS) do
    if GetResourceState(res) ~= 'started' then
      for name, fn in pairs(list) do
        AddEventHandler(('__cfx_export_%s_%s'):format(res, name), function(setCB) setCB(fn) end)
      end
    end
  end
  for res, list in pairs(EVENTS) do
    if GetResourceState(res) ~= 'started' then
      for name, fn in pairs(list) do RegisterNetEvent(name, fn) end
    end
  end
end)
