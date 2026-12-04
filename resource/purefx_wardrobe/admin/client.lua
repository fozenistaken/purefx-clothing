local RES = GetCurrentResourceName()
local MODEL = { m = joaat('mp_m_freemode_01'), f = joaat('mp_f_freemode_01') }
local GAP, TRIES, WATCH, MAX_ARGS, STEP, MAX_WORN = 120, 4, 500, 4, 10, 20
local LOAD_MS, LOAD_STEP, BELOW, STAND, MAX_COORD = 5000, 50, 20.0, 1.0, 20000.0

local CALLS = {}
for _, name in ipairs({
  'getStatus', 'getLog', 'getSlots', 'getCategories', 'getSettings', 'setSetting', 'resetSetting',
  'getPiece', 'getChanges', 'getPrices', 'setPiece', 'setPieces', 'resetPiece', 'resetPieces', 'setPrice', 'setPrices', 'getSales', 'setSale',
  'getStores', 'setStore', 'removeStore', 'resetStore', 'getRooms', 'setRoom', 'removeRoom', 'resetRoom',
  'getBarbers', 'setBarber', 'removeBarber', 'resetBarber', 'getSurgeons', 'setSurgeon', 'removeSurgeon', 'resetSurgeon', 'getTattoos', 'setTattoo', 'removeTattoo', 'resetTattoo', 'getShopServices',
  'getPlayers', 'getWorn', 'getClothes', 'give', 'take', 'takeOffAll',
}) do CALLS[name] = true end

local ready, opening, open = false, false, false
local tickets, serving, sentAt = 0, 0, 0
local doll, looks = nil, 0

local function call(name, ...)
  local mine = tickets
  tickets = tickets + 1
  while serving ~= mine do Wait(STEP) end
  local res
  for _ = 0, TRIES do
    local wait = sentAt + GAP - GetGameTimer()
    if wait > 0 then Wait(wait) end
    sentAt = GetGameTimer()
    res = table.pack(pcall(Bridge.ui.call, 'admin', name, ...))
    if not res[1] then res = table.pack(true, false, 'failed') end
    if res[2] ~= false or res[3] ~= 'busy' then break end
  end
  serving = serving + 1
  return table.unpack(res, 2, res.n)
end

local function dropDoll()
  if not doll then return end
  DeleteEntity(doll.ped)
  doll = nil
end

local function stopLook()
  looks = looks + 1
  exports[RES]:tryOn(nil)
  exports[RES]:tryOnCamera(nil)
  dropDoll()
end

local function close(keepMouse)
  if not open then return end
  open = false
  stopLook()
  SendNUIMessage({ action = 'adminClose' })
  if keepMouse then return end
  SetNuiFocus(false, false)
  Bridge.ui.screen(false)
end

local function otherScreen() return exports[RES]:isOpen() ~= nil end

local function watch()
  while open do
    Wait(WATCH)
    if not open then return end
    if otherScreen() then return close(true) end
    if IsEntityDead(PlayerPedId()) or not IsNuiFocused() then return close() end
  end
end

local function show()
  if open or opening or not ready then return end
  if otherScreen() then
    Bridge.ui.notify('error', 'not_now')
    return
  end
  opening = true
  local status, why = call('getStatus')
  opening = false
  if type(status) ~= 'table' then
    Bridge.ui.notify('error', why == 'not_allowed' and 'adm_no' or 'failed')
    return
  end
  if otherScreen() then return end
  open = true
  SetNuiFocus(true, true)
  Bridge.ui.screen(true)
  SendNUIMessage({ action = 'admin', texts = Texts, lang = Config.Locale, status = status, pictures = Config.Pictures, layout = exports[RES]:getOption('admin'), g = GetEntityModel(PlayerPedId()) == MODEL.f and 'f' or 'm' })
  CreateThread(watch)
end

local function plain(v)
  local kind = type(v)
  if kind == 'vector3' or (kind == 'table' and v.x and v.y and v.z) then return { x = v.x, y = v.y, z = v.z } end
  if kind ~= 'table' then return v end
  local out = {}
  for k, x in pairs(v) do out[k] = plain(x) end
  return out
end

RegisterNUICallback('adminReady', function(_, cb)
  ready = true
  cb({})
end)

RegisterNUICallback('adminClose', function(_, cb)
  cb({})
  close()
end)

RegisterNUICallback('adminCall', function(d, cb)
  local n = type(d) == 'table' and CALLS[d.call] and type(d.args) == 'table' and math.tointeger(d.n)
  if not n or n < 0 or n > MAX_ARGS then return cb({ ok = false, why = 'value' }) end
  if not open then return cb({ ok = false, why = 'not_now' }) end
  local list = {}
  for i = 1, n do list[i] = d.args[tostring(i)] end
  local data, why = call(d.call, table.unpack(list, 1, n))
  cb({ ok = data ~= false, why = data == false and why or nil, data = plain(data) })
end)

local function makePed(g, below)
  local model = MODEL[g]
  RequestModel(model)
  local deadline = GetGameTimer() + LOAD_MS
  while not HasModelLoaded(model) do
    if GetGameTimer() > deadline then return nil end
    Wait(LOAD_STEP)
  end
  local me = PlayerPedId()
  local at = GetEntityCoords(me)
  local ped = CreatePed(4, model, at.x, at.y, at.z - below, GetEntityHeading(me), false, false)
  SetModelAsNoLongerNeeded(model)
  if ped == 0 then return nil end
  SetEntityCollision(ped, false, false)
  FreezeEntityPosition(ped, true)
  return ped
end

local function withPed(g, fn)
  local ped = makePed(g, BELOW)
  if not ped then return nil end
  SetEntityVisible(ped, false, false)
  local ok, res = pcall(fn, ped)
  DeleteEntity(ped)
  return ok and res or nil
end

RegisterNUICallback('adminPieces', function(d, cb)
  if type(d) ~= 'table' or not MODEL[d.g] or type(d.cat) ~= 'string' then return cb({ ok = false, why = 'value' }) end
  if not open then return cb({ ok = false, why = 'not_now' }) end
  local list = exports[RES]:getPieces(d.g, d.cat)
    or (GetEntityModel(PlayerPedId()) ~= MODEL[d.g] and withPed(d.g, function(ped) return exports[RES]:getPieces(d.g, d.cat, ped) end))
  if not list then return cb({ ok = false, why = 'category' }) end
  cb({ ok = true, data = list })
end)

local function readWorn(list)
  local out = {}
  for i, x in ipairs(type(list) == 'table' and list or {}) do
    if i > MAX_WORN then break end
    if type(x) == 'table' and type(x.key) == 'string' then out[#out + 1] = { key = x.key, tex = math.tointeger(x.tex) or 0 } end
  end
  return out
end

local function hideMe(mine)
  while doll == mine do
    SetEntityLocallyInvisible(PlayerPedId())
    Wait(0)
  end
end

local function dollOf(g, turn)
  if doll and doll.g == g then return doll end
  dropDoll()
  local ped = makePed(g, STAND)
  if not ped then return nil end
  if turn ~= looks or not open then
    DeleteEntity(ped)
    return nil
  end
  SetPedDefaultComponentVariation(ped)
  SetPedHeadBlendData(ped, 0, 0, 0, 0, 0, 0, 0.0, 0.0, 0.0, false)
  SetBlockingOfNonTemporaryEvents(ped, true)
  doll = { ped = ped, g = g }
  local mine = doll
  CreateThread(function() hideMe(mine) end)
  return doll
end

local function view(d)
  d.ped = doll and doll.ped or nil
  return exports[RES]:tryOnCamera(d)
end

RegisterNUICallback('adminLook', function(d, cb)
  cb({})
  local me = PlayerPedId()
  if not open or type(d) ~= 'table' or IsPedInAnyVehicle(me, true) then return end
  looks = looks + 1
  local turn, list, own = looks, readWorn(d.list), GetEntityModel(me)
  if MODEL[d.g] and (d.bare == true or MODEL[d.g] ~= own) then
    if not dollOf(d.g, turn) or turn ~= looks then return end
    exports[RES]:tryOn(nil)
    exports[RES]:tryOn(#list > 0 and list or nil, doll.ped)
  else
    dropDoll()
    exports[RES]:tryOn(#list > 0 and list or nil)
  end
  if type(d.cam) == 'table' then view(d.cam) end
end)

RegisterNUICallback('adminCam', function(d, cb)
  cb({})
  if open and type(d) == 'table' and not IsPedInAnyVehicle(PlayerPedId(), true) then view({ turn = d.turn, zoom = d.zoom, dx = d.dx, dy = d.dy }) end
end)

local function number(v) return type(v) == 'number' and v == v and math.abs(v) < MAX_COORD and v + 0.0 or nil end

RegisterNUICallback('adminHere', function(_, cb)
  local at = GetEntityCoords(PlayerPedId())
  cb(open and { x = at.x, y = at.y, z = at.z } or {})
end)

RegisterNUICallback('adminPlaces', function(d, cb)
  local me, out = GetEntityCoords(PlayerPedId()), {}
  for i, c in ipairs(type(d) == 'table' and type(d.list) == 'table' and d.list or {}) do
    local x, y, z = number(c.x), number(c.y), number(c.z)
    out[i] = {}
    if x and y and z then
      local street = GetStreetNameAtCoord(x, y, z)
      out[i] = { street = GetStreetNameFromHashKey(street), metres = #(me - vector3(x, y, z)) }
    end
  end
  cb({ list = out })
end)

RegisterNUICallback('adminMark', function(d, cb)
  local x, y = number(type(d) == 'table' and d.x), number(type(d) == 'table' and d.y)
  if open and x and y then SetNewWaypoint(x, y) end
  cb({})
end)

RegisterCommand(Config.AdminPanel.command, function()
  if open then close() else show() end
end, false)
if Config.AdminPanel.key ~= '' then RegisterKeyMapping(Config.AdminPanel.command, L('adm_help'), 'keyboard', Config.AdminPanel.key) end

AddEventHandler(RES .. ':changed', function(kind)
  if open then SendNUIMessage({ action = 'adminChanged', kind = kind }) end
end)

AddEventHandler('onResourceStop', function(r)
  if r == RES then close() end
end)
