local H = require('harness')

local function world(g)
  local w = { hair = { coll = '', li = 15, tex = 2 }, colls = { '', 'mp_f_gunrunning_hair_01' }, model = H.joaat(g == 'f' and 'mp_f_freemode_01' or 'mp_m_freemode_01') }
  local function global(c) return (c.coll == '' and 0 or 100) + c.li end
  local e = H.new({ side = 'client', globals = {
    PlayerPedId = function() return 1 end,
    GetEntityModel = function() return w.model end,
    GetPedCollectionsCount = function() return #w.colls end,
    GetPedCollectionName = function(_, i) return w.colls[i + 1] end,
    GetNumberOfPedCollectionDrawableVariations = function(_, _, coll)
      for _, c in ipairs(w.colls) do if c == coll then return coll == '' and 80 or 40 end end
      return 0
    end,
    GetPedDrawableVariationCollectionName = function() return w.hair.coll end,
    GetPedDrawableVariationCollectionLocalIndex = function() return w.hair.li end,
    GetPedTextureVariation = function() return w.hair.tex end,
    GetPedDrawableVariation = function() return global(w.hair) end,
    SetPedComponentVariation = function(_, comp, li, tex) if comp == 2 then w.hair = { coll = '', li = li, tex = tex } end end,
    SetPedCollectionComponentVariation = function(_, comp, coll, li, tex) if comp == 2 then w.hair = { coll = coll, li = li, tex = tex } end end,
    GetPedHairColor = function() return 3 end,
    GetPedHairHighlightColor = function() return 4 end,
    GetPedEyeColor = function() return 1 end,
    GetPedFaceFeature = function() return 0.0 end,
    GetPedHeadOverlayData = function() return true, 255, 0, 0, 0, 0.0 end,
  } })
  e.Citizen = { PointerValueIntInitialized = function() end, PointerValueFloatInitialized = function() end, InvokeNative = function() return 0, 0, 0, 0, 0, 0, 0.5, 0.5, 0.0 end }
  e.Config = { HairHide = { m = { fallback = { '', 1 }, styles = { [':20'] = { '', 43 } } }, f = { fallback = { 'mp_f_gunrunning_hair_01', 24 }, styles = {} } } }
  local registered = {}
  e.Bridge = { onReady = function(fn) fn() end, creator = { onApplied = function(fn) registered.applied = fn end }, ui = { onPedChanged = function(fn) registered.ped = fn end } }
  e.load('shared/look.lua')
  e.load('client/ped.lua')
  e.load('client/hair.lua')
  return e, w, registered
end

H.test('hair: hiding puts on the fallback or the own tied style, and showing puts the real hair back', function()
  local e, w = world('m')
  H.eq(e.callNui('hairHide', { on = true }), { on = true })
  H.eq(w.hair, { coll = '', li = 1, tex = 0 })
  H.eq(e.callNui('hairHide', { on = false }), { on = false })
  H.eq(w.hair, { coll = '', li = 15, tex = 2 })
  w.hair = { coll = '', li = 20, tex = 1 }
  e.Hair.set(true)
  H.eq(w.hair.li, 43)
  e, w = world('f')
  e.Hair.set(true)
  H.eq({ w.hair.coll, w.hair.li }, { 'mp_f_gunrunning_hair_01', 24 })
end)

H.test('hair: everything that reads the look gets the real hair while it is hidden', function()
  local e, w = world('m')
  e.Hair.set(true)
  local head = e.Ped.getHead(1)
  H.eq({ head.hair.li, head.hair.texture, head.hair.style, w.hair.li }, { 15, 2, 15, 1 })
end)

H.test('hair: the creator and barber show the real hair, and it hides again after; a new look is hidden again', function()
  local e, w, reg = world('m')
  e.Hair.set(true)
  e.Hair.pause(true)
  H.eq(w.hair.li, 15)
  w.hair = { coll = '', li = 30, tex = 0 }
  e.Hair.pause(false)
  H.eq(w.hair.li, 1)
  H.eq(e.Ped.getHead(1).hair.li, 30)
  w.hair = { coll = '', li = 31, tex = 0 }
  reg.applied()
  H.eq({ w.hair.li, e.Ped.getHead(1).hair.li }, { 1, 31 })
  w.hair = { coll = '', li = 32, tex = 0 }
  reg.ped()
  H.eq(e.Ped.getHead(1).hair.li, 32)
end)

H.test('hair: a style that is missing in this game, or a ped that is not freemode, is left alone', function()
  local e, w = world('f')
  w.colls = { '' }
  e.Hair.set(true)
  H.eq(w.hair.li, 15)
  e, w = world('m')
  w.model = 7
  H.eq(e.callNui('hairHide', { on = true }), { on = true })
  H.eq(w.hair.li, 15)
end)
