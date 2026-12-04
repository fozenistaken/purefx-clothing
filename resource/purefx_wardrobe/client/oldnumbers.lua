local RES = GetCurrentResourceName()
local SERVER = 65535
local MODELS = { m = `mp_m_freemode_01`, f = `mp_f_freemode_01` }
local PROPS = { 0, 1, 2, 6, 7 }
local STEP, LOAD_MS, BELOW = 400, 10000, 50.0

local function runs(count, read)
  local out, last = {}, nil
  for d = 0, count - 1 do
    local coll, li = read(d)
    coll = coll or ''
    if last and last[1] == coll and last[2] + last[3] == li then
      last[3] = last[3] + 1
    else
      last = { coll, li, 1 }
      out[#out + 1] = last
    end
    if d % STEP == STEP - 1 then Wait(0) end
  end
  return out
end

local function numbersOf(model)
  RequestModel(model)
  local stop = GetGameTimer() + LOAD_MS
  while not HasModelLoaded(model) do
    if GetGameTimer() > stop then return nil end
    Wait(0)
  end
  local at = GetEntityCoords(PlayerPedId())
  local ped = CreatePed(4, model, at.x, at.y, at.z - BELOW, 0.0, false, false)
  SetModelAsNoLongerNeeded(model)
  if ped == 0 then return nil end
  FreezeEntityPosition(ped, true)
  SetEntityVisible(ped, false, false)
  local out = {}
  for c = 0, 11 do
    out[tostring(c)] = runs(GetNumberOfPedDrawableVariations(ped, c), function(d)
      return GetPedCollectionNameFromDrawable(ped, c, d), GetPedCollectionLocalIndexFromDrawable(ped, c, d)
    end)
  end
  for _, a in ipairs(PROPS) do
    out['p' .. a] = runs(GetNumberOfPedPropDrawableVariations(ped, a), function(d)
      return GetPedCollectionNameFromProp(ped, a, d), GetPedCollectionLocalIndexFromProp(ped, a, d)
    end)
  end
  DeleteEntity(ped)
  return out
end

RegisterNetEvent(RES .. ':oldNumbers', function()
  if source ~= SERVER then return end
  local m, f = numbersOf(MODELS.m), numbersOf(MODELS.f)
  Bridge.ui.call('oldNumbers', m and f and { m = m, f = f } or false)
end)
