local H = require('harness')
local W = {}

W.MALE, W.FEMALE = H.joaat('mp_m_freemode_01'), H.joaat('mp_f_freemode_01')

W.FILES = {
  ['data/match_m.json'] = [[{"tops":{
    "pack_m1:2":{"a":["",4],"s":{"t":["pack_m2",10],"b":["pack_m2",20]},"ta":["pack_m4",3],"ba":["pack_m4",9]},
    "pack_m1:3":{"a":["",5],"s":{"t":["pack_m2",11]},"o":1},
    "pack_m1:4":{"a":["",6]},
    "pack_m1:30":{"a":["",4],"s":{"t":["pack_m2",10]},"ta":["pack_m4",3]}},"hide":{"1":["pack_m1:143"],"p0":["pack_m1:94"],"11":["pack_m1:124","pack_m1:125"],"8":["pack_m3:105"]}}]],
  ['data/match_f.json'] = '{}',
  ['data/script_data.json'] = [[{"pieces":{"m:pack_m1:11:30":{"arm":"m:base:3:2","shirt":"none"},
    "m:pack_m1:1:143":{"job":"police"},"m:pack_m1:11:124":{"job":"police"},"m:pack_m1:11:125":{"job":"police"},"m:pack_m3:8:105":{"job":"police"},
    "m:pack_m1:p0:94":{"job":"police"},"m:pack_m1:9:7":{"job":"fire"}}}]],
  ['data/gloves_m.json'] = '[{"c":"pack_m3","l":2,"t":3},{"c":"pack_m3","l":4,"t":1,"k":1}]',
  ['data/gloves_f.json'] = '[]',
  ['data/gear_m.json'] = '[{"c":"pack_m3","l":105,"job":true},{"c":"","l":20}]',
  ['data/gear_f.json'] = '[]',
  ['data/handless_m.json'] = '{":4":["pack_m4",1],"pack_m4:3":["pack_m4",2]}',
  ['data/handless_f.json'] = '{}',
}

function W.new(opts)
  opts = opts or {}
  local ped = { comps = {}, props = {}, model = W.MALE, id = 1 }
  local colls = { '', 'Pack_M1', 'pack_m2', 'pack_m3', 'pack_m4' }
  local e = H.new({ side = 'client', files = setmetatable(opts.data or {}, { __index = W.FILES }), resources = opts.resources, exports = opts.exports })
  local function set(k, fn) e[k] = fn end
  set('PlayerPedId', function() return ped.id end)
  set('GetEntityModel', function() return ped.model end)
  set('GetPedCollectionsCount', function() return #colls end)
  set('GetPedCollectionName', function(_, i) return colls[i + 1] end)
  set('GetNumberOfPedCollectionDrawableVariations', function() return 400 end)
  set('GetNumberOfPedCollectionPropDrawableVariations', function() return 200 end)
  set('GetNumberOfPedCollectionTextureVariations', function() return 4 end)
  set('GetNumberOfPedCollectionPropTextureVariations', function() return 2 end)
  set('GetPedDrawableVariationCollectionName', function(_, c) return (ped.comps[c] or { '' })[1] end)
  set('GetPedDrawableVariationCollectionLocalIndex', function(_, c) return (ped.comps[c] or { '', 0 })[2] end)
  set('GetPedTextureVariation', function(_, c) return (ped.comps[c] or { '', 0, 0 })[3] end)
  set('GetPedDrawableVariation', function(_, c) return (ped.comps[c] or { '', 0 })[2] end)
  set('SetPedComponentVariation', function(_, c, li, tex) ped.comps[c] = { '', li, tex } end)
  set('SetPedCollectionComponentVariation', function(_, c, coll, li, tex) ped.comps[c] = { coll, li, tex } end)
  set('GetPedPropIndex', function(_, a) return ped.props[a] and ped.props[a][2] or -1 end)
  set('GetPedPropCollectionName', function(_, a) return ped.props[a][1] end)
  set('GetPedPropCollectionLocalIndex', function(_, a) return ped.props[a][2] end)
  set('GetPedPropTextureIndex', function(_, a) return ped.props[a][3] end)
  set('SetPedPropIndex', function(_, a, li, tex) ped.props[a] = { '', li, tex } end)
  set('SetPedCollectionPropIndex', function(_, a, coll, li, tex) ped.props[a] = { coll, li, tex } end)
  set('ClearPedProp', function(_, a) ped.props[a] = nil end)
  set('GetEntityCoords', function() return H.vec(0, 0, 0) end)
  set('GetEntityHeading', function() return 0.0 end)
  set('GetFinalRenderedCamCoord', function() return H.vec(0, 2, 0) end)
  set('GetFinalRenderedCamRot', function() return H.vec(0, 0, 180) end)
  set('CreateCam', function() return 5 end)
  set('GetAspectRatio', function() return 16 / 9 end)
  set('GetGamePool', function() return {} end)
  set('GetClockHours', function() return 12 end)
  set('DrawLightWithRange', function() end)
  set('SetEntityLocallyInvisible', function() end)
  set('GetEntityHealth', function() return 200 end)
  set('GetScreenCoordFromWorldCoord', function(x, _, z) return true, 0.5 + x * 0.1, 0.5 - z * 0.25 end)
  for _, n in ipairs({ 'IsPedRagdoll', 'IsPedFalling', 'IsPedSwimming', 'IsPedClimbing' }) do set(n, function() return false end) end
  set('StartExpensiveSynchronousShapeTestLosProbe', function() return 1 end)
  set('StartShapeTestCapsule', function() return 1 end)
  set('GetShapeTestResult', function() return 2, false, H.vec(0, 0, 0) end)
  set('IsNuiFocused', function() return e.nuiFocus == true end)
  for _, n in ipairs({ 'SetCamCoord', 'PointCamAtCoord', 'SetCamFov', 'SetCamActive', 'RenderScriptCams', 'DestroyCam', 'FreezeEntityPosition', 'ClearPedTasks', 'SetEntityHeading',
    'IsScreenFadedOut', 'IsPlayerSwitchInProgress', 'IsPedInAnyVehicle', 'IsEntityDead' }) do set(n, function() end) end
  local t = { e = e, ped = ped, calls = {}, spots = {}, notes = {}, pedChanged = {}, done = {}, applied = {}, loaded = {}, unloaded = {}, jobs = {}, sentCalls = {} }
  t.answer = { prices = { prices = {}, list = {}, default = 100, admin = false } }
  e.Bridge = {
    names = { creator = 'illenium-appearance' },
    onReady = function(fn) if t.isReady then fn() else t.ready = t.ready or {} t.ready[#t.ready + 1] = fn end end,
    framework = {
      isLoaded = function() return t.isLoaded ~= false end,
      onLoaded = function(fn) t.loaded[#t.loaded + 1] = fn end,
      onUnloaded = function(fn) t.unloaded[#t.unloaded + 1] = fn end,
      onJob = function(fn) t.jobs[#t.jobs + 1] = fn end,
      getJob = function() return t.job end,
      isBusy = function() return t.busy == true end,
    },
    ui = {
      call = function(name, ...)
        t.sentCalls[#t.sentCalls + 1] = { name, ... }
        if t.callWait then e.Wait(t.callWait) end
        local a = t.answer[name]
        if type(a) == 'function' then return a(...) end
        if a == nil then return true end
        return a
      end,
      notify = function(kind, key, ...) t.notes[#t.notes + 1] = { kind, key, ... } end,
      spot = function(def)
        t.spots[#t.spots + 1] = def
        return { remove = function() def.removed = true end }
      end,
      blips = function(list, group)
        if group then t.roomBlips = list else t.blips = list end
      end,
      screen = function(on) t.screen = on end,
      onPedChanged = function(fn) t.pedChanged[#t.pedChanged + 1] = fn end,
      clearPrompt = function() end,
    },
    creator = {
      onDone = function(fn) t.done[#t.done + 1] = fn end,
      onApplied = function(fn) t.applied[#t.applied + 1] = fn end,
      isOpen = function() return t.creatorOpen == true end,
      canReopen = function() return t.canReopen == true end,
      reopen = function() t.reopened = (t.reopened or 0) + 1 end,
      settled = function() t.settled = (t.settled or 0) + 1 end,
    },
  }
  e.load('config.lua')
  if not opts.motions then e.Config.Motions = false end
  if opts.config then opts.config(e.Config) end
  e.load('shared/locale.lua')
  e.load('shared/pieces.lua')
  e.load('shared/live.lua')
  e.load('shared/look.lua')
  for _, f in ipairs(opts.files or {}) do
    e.load('client/' .. f .. '.lua')
    if f == 'ped' then e.load('client/hair.lua') end
  end
  function t.go()
    if t.held then e.Bridge.framework, t.held = t.held, nil end
    t.isReady = true
    for _, fn in ipairs(t.ready or {}) do fn() end
    t.ready = {}
  end
  if opts.late then t.held, e.Bridge.framework = e.Bridge.framework, nil else t.go() end
  function t.worn(w) e.fire('purefx_wardrobe:worn', 65535, w) end
  function t.all(list, ...)
    for _, fn in ipairs(list) do e.spawn(fn, ...) end
  end
  function t.called(name)
    local n = 0
    for _, c in ipairs(t.sentCalls) do if c[1] == name then n = n + 1 end end
    return n
  end
  return t
end

return W
