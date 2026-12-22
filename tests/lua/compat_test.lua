local H = require('harness')

local MALE = H.joaat('mp_m_freemode_01')

local function world(opts)
  opts = opts or {}
  local w = { comps = {}, props = {}, calls = {}, uniform = nil, civil = 0, head = nil, tattoos = nil, peds = {} }
  local e = H.new({ side = 'client', resources = opts.resources, globals = {
    PlayerPedId = function() return 1 end,
    GetEntityModel = function(p) return p == 9 and 77 or MALE end,
    GetPedDrawableVariation = function(p, c) return (w.comps[p .. ':' .. c] or { 0, 0 })[1] end,
    GetPedTextureVariation = function(p, c) return (w.comps[p .. ':' .. c] or { 0, 0 })[2] end,
    GetPedPropIndex = function(p, a) return (w.props[p .. ':' .. a] or { -1, 0 })[1] end,
    GetPedPropTextureIndex = function(p, a) return (w.props[p .. ':' .. a] or { -1, 0 })[2] end,
    SetPedComponentVariation = function(p, c, d, t) w.comps[p .. ':' .. c] = { d, t } end,
    SetPedPropIndex = function(p, a, d, t) w.props[p .. ':' .. a] = { d, t } end,
    ClearPedProp = function(p, a) w.props[p .. ':' .. a] = nil end,
  } })
  e.Config = { Locale = 'en', Compat = opts.compat ~= false }
  e.load('shared/look.lua')
  local h = { headBlend = { shapeFirst = 1 }, faceFeatures = {}, headOverlays = {}, hair = { style = 4, texture = 1, color = 2, highlight = 3 }, eyeColor = 5 }
  e.Ped = {
    getHead = function(p) w.calls[#w.calls + 1] = { 'getHead', p } return e.Look.clean(h) end,
    setHead = function(p, head) w.peds[p] = head end,
    setTattoos = function(p, list) w.tattoos = { p, list } end,
    tattoos = function(p) return w.tattoos and w.tattoos[1] == p and w.tattoos[2] or {} end,
    look = function() return { ['11'] = { '', w.comps['1:11'] and w.comps['1:11'][1] or 0, 0 } } end,
    gender = function(p) return p == 9 and nil or 'm' end,
    setModel = function(m) w.model = m return 1 end,
    components = function(p)
      local out = {}
      for c = 0, 11 do out[c + 1] = { component_id = c, drawable = e.GetPedDrawableVariation(p, c), texture = e.GetPedTextureVariation(p, c) } end
      return out
    end,
    props = function(p)
      local out = {}
      for i, a in ipairs({ 0, 1, 2, 6, 7 }) do out[i] = { prop_id = a, drawable = e.GetPedPropIndex(p, a), texture = e.GetPedPropTextureIndex(p, a) } end
      return out
    end,
  }
  e.Peds = { nameOf = function(hash) return hash == 77 and 'a_c_boar' or nil end }
  e.Dress = { uniform = function(look) w.uniform = look end, civil = function() w.civil = w.civil + 1 end }
  e.Bridge = { names = { creator = opts.creator or 'purefx' }, onReady = function(fn) fn() end, ui = { call = function(n) w.calls[#w.calls + 1] = { n } if n == 'lookGet' then return { head = e.Look.clean(h) } end end, notify = function() end } }
  e.Creator = { edit = function(cancel, onClose) w.creator = { cancel, onClose } return true end }
  e.Screen = { open = function() w.screen = (w.screen or 0) + 1 end }
  e.Shops = { open = function(kind) w.shop = kind return true end }
  e.load('client/compat.lua')
  local function export(res, name)
    local fn
    e.fire(('__cfx_export_%s_%s'):format(res, name), '', function(f) fn = f end)
    return fn
  end
  return e, w, export
end

H.test('compat: illenium and fivem-appearance getters answer in their own shapes', function()
  local e, w, export = world()
  w.comps['1:11'], w.props['1:0'] = { 15, 2 }, { 4, 1 }
  H.eq(export('illenium-appearance', 'getPedModel')(1), 'mp_m_freemode_01')
  H.eq(export('illenium-appearance', 'getPedModel')(9), 'a_c_boar')
  H.eq(export('illenium-appearance', 'setPlayerModel')('s_m_y_cop_01'), 1)
  H.eq(w.model, 's_m_y_cop_01')
  H.eq(export('illenium-appearance', 'getPedComponents')(1)[12], { component_id = 11, drawable = 15, texture = 2 })
  H.eq(export('illenium-appearance', 'getPedProps')(1)[1], { prop_id = 0, drawable = 4, texture = 1 })
  H.eq(export('illenium-appearance', 'getPedHair')(1), { style = 4, texture = 1, color = 2, highlight = 3 })
  local a = export('fivem-appearance', 'getPedAppearance')(1)
  H.eq({ a.model, a.headBlend.shapeFirst, a.eyeColor, #a.components, #a.props }, { 'mp_m_freemode_01', 1, 5, 12, 5 })
  H.eq(type(export('fivem-appearance', 'getPedTattoos')), 'function')
end)

H.test('compat: a look put on the player becomes a uniform; on another ped it goes straight on', function()
  local e, w, export = world()
  local look = { model = 'mp_m_freemode_01', components = { { component_id = 11, drawable = 9, texture = 0 } }, props = { { prop_id = 0, drawable = -1, texture = 0 } },
    headBlend = { shapeFirst = 3 }, faceFeatures = {}, headOverlays = {}, hair = { style = 1 }, eyeColor = 2, tattoos = { ZONE_TORSO = { { collection = 'c', hashMale = 'T', hashFemale = 'T' } } } }
  export('illenium-appearance', 'setPedAppearance')(1, look)
  H.eq({ w.comps['1:11'][1], w.peds[1].headBlend.shapeFirst, w.uniform['11'][2], w.tattoos[2][1].name }, { 9, 3, 9, 'T' })
  export('illenium-appearance', 'setPedComponents')(5, { { component_id = 4, drawable = 7, texture = 1 }, { component_id = 2, drawable = 3, texture = 0 } })
  H.eq({ w.comps['5:4'], w.comps['5:2'] }, { { 7, 1 }, nil })
end)

H.test('compat: qb-clothing outfits, player clothing and skin reloads land where they should', function()
  local e, w = world()
  e.fire('qb-clothing:client:loadOutfit', '', { outfitData = { torso2 = { item = 55, texture = 1 }, pants = { item = 25, texture = 0 }, hat = { item = -1, texture = 0 } } })
  H.eq({ w.comps['1:11'], w.comps['1:4'], w.props['1:0'] }, { { 55, 1 }, { 25, 0 }, nil })
  H.ok(w.uniform)
  e.fire('qb-clothing:client:loadPlayerClothing', '', { model = 'mp_m_freemode_01', components = { { component_id = 6, drawable = 4, texture = 0 } }, headBlend = { shapeFirst = 8 }, faceFeatures = {}, headOverlays = {}, hair = {} }, 5)
  H.eq({ w.comps['5:6'], w.peds[5].headBlend.shapeFirst }, { { 4, 0 }, 8 })
  e.fire('qb-clothes:loadPlayerSkin', '')
  e.fire('illenium-appearance:client:reloadSkin', '')
  H.eq({ w.civil, w.peds[1].hair.style }, { 2, 4 })
  e.fire('qb-clothing:client:openMenu', '')
  e.fire('illenium-appearance:client:OpenBarberShop', '')
  H.eq({ w.screen, w.shop }, { 1, 'barber' })
end)

H.test('compat: skinchanger answers ESX with the same look, and esx_skin opens the creator', function()
  local e, w, export = world()
  local skin
  e.fire('skinchanger:getSkin', '', function(s) skin = s end)
  H.eq({ skin.model, skin.hair.style }, { 'mp_m_freemode_01', 4 })
  H.eq(export('skinchanger', 'GetSkin')().eyeColor, 5)
  e.fire('skinchanger:loadSkin', '', { model = 'mp_m_freemode_01', components = { { component_id = 11, drawable = 3, texture = 0 } }, headBlend = { shapeFirst = 6 }, faceFeatures = {}, headOverlays = {}, hair = {} })
  H.eq({ w.comps['1:11'], w.peds[1].headBlend.shapeFirst }, { { 3, 0 }, 6 })
  e.fire('skinchanger:loadSkin', '', { sex = 0, tshirt_1 = 15 })
  H.eq(w.comps['1:11'], { 3, 0 })
  e.fire('esx_skin:openSaveableMenu', '')
  H.eq(w.creator[1], false)
end)

H.test('compat: nothing answers when the real resource runs, when compat is off, or when PureFX is not the creator', function()
  local _, _, export = world({ resources = { ['illenium-appearance'] = 'started' } })
  H.eq(export('illenium-appearance', 'getPedHair'), nil)
  H.eq(type(export('fivem-appearance', 'getPedHair')), 'function')
  _, _, export = world({ compat = false })
  H.eq(export('fivem-appearance', 'getPedHair'), nil)
  _, _, export = world({ creator = 'illenium-appearance' })
  H.eq(export('qb-clothing', 'getPedHair'), nil)
  H.eq(export('fivem-appearance', 'getPedHair'), nil)
end)

H.test('compat: the tattoos the ped has are read back, so putting a saved look on again keeps them', function()
  local e, w, export = world()
  local list = { { collection = 'c', name = 'T', zone = 'ZONE_TORSO' } }
  w.tattoos = { 1, list }
  local a = export('illenium-appearance', 'getPedAppearance')(1)
  H.eq(#a.tattoos.ZONE_TORSO, 1)
  export('illenium-appearance', 'setPedAppearance')(1, a)
  H.eq({ #w.tattoos[2], w.tattoos[2][1].name }, { 1, 'T' })
  H.eq(#export('fivem-appearance', 'getPedTattoos')().ZONE_TORSO, 1)
end)
