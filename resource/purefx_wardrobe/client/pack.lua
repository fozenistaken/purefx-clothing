local RES = GetCurrentResourceName()
local CHECK, HOLD = 250, 25000

Pack = {}

local open, shown, health = false, false, 0
local waiting = {}

local function answerAll(what)
  local list = waiting
  waiting = {}
  for _, cb in ipairs(list) do cb(what) end
end

local function wardrobe()
  local data = Bridge.ui.call('wardrobe')
  return type(data) == 'table' and data or nil
end

function Pack.isShown() return shown end

function Pack.close()
  if not open then return end
  open = false
  if shown then
    shown = false
    Camera.off()
    FreezeEntityPosition(PlayerPedId(), false)
  end
  answerAll({ closed = true })
end

local function watch()
  while open and shown do
    local now = GetEntityHealth(PlayerPedId())
    if now < health or Screen.unfit() then return Pack.close() end
    health = now
    Wait(CHECK)
  end
end

local function show()
  if TryOn then TryOn.stop() end
  local p = PlayerPedId()
  shown, health = true, GetEntityHealth(p)
  FreezeEntityPosition(p, true)
  ClearPedTasks(p)
  Camera.on()
  CreateThread(watch)
end

RegisterNUICallback('packOpen', function(_, cb)
  if not Menu.ready or not Bridge.framework or not Bridge.framework.isLoaded() then cb({ ok = false }) return end
  Screen.close()
  local data = Bridge.ui.call('pack')
  if type(data) ~= 'table' then cb({ ok = false }) return end
  if not open then
    open = true
    if not Menu.isOpen() and not Screen.unfit() and Ped.gender(PlayerPedId()) then show() end
  end
  cb({ ok = true, ped = shown, hair = Hair.on, layout = Pieces.option('inventory'), slots = Screen.slots(), texts = Texts, lang = Config.Locale, data = data })
end)

RegisterNUICallback('packClose', function(_, cb)
  Pack.close()
  cb({})
end)

RegisterNUICallback('packFrame', function(d, cb)
  if shown then Camera.stand(d) end
  cb({})
end)

RegisterNUICallback('packWait', function(_, cb)
  if not open then cb({ closed = true }) return end
  waiting[#waiting + 1] = cb
  SetTimeout(HOLD, function()
    for i, x in ipairs(waiting) do
      if x == cb then
        table.remove(waiting, i)
        return cb({})
      end
    end
  end)
end)

AddEventHandler(RES .. ':wornChanged', function()
  if #waiting == 0 then return end
  local data = wardrobe()
  if data then answerAll({ data = data }) end
end)

local function answer(fn)
  return function(d, cb)
    local ok = open and fn(d) == true
    cb({ ok = ok, data = open and wardrobe() or nil })
  end
end

RegisterNUICallback('packWear', answer(function(d) return Dress.wear(d.slot) end))
RegisterNUICallback('packTakeOff', answer(function(d) return Bridge.ui.call('takeOff', d.key, d.slot) end))
RegisterNUICallback('packStrip', answer(function() return Bridge.ui.call('strip') end))

local function give() return open and Bridge.inventory and Bridge.inventory.give or nil end

RegisterNUICallback('packPeople', function(_, cb)
  local list = give() and Bridge.ui.call('people')
  cb({ people = type(list) == 'table' and list or {} })
end)

RegisterNUICallback('packItems', function(_, cb)
  cb({ items = open and Bridge.inventory and Bridge.inventory.items and Bridge.inventory.items() or nil })
end)

RegisterNUICallback('packGive', function(d, cb)
  local to, id, n, slot = give(), Pieces.whole(d.id, 1, 65535), Pieces.whole(d.n, 1, 1000000), Pieces.whole(d.slot, 1, 1000)
  cb({ ok = to ~= nil and id ~= nil and n ~= nil and slot ~= nil and to(id, slot, n) == true })
end)

Bridge.onReady(function() Bridge.framework.onUnloaded(Pack.close) end)

AddEventHandler('onResourceStop', function(r)
  if r == RES then Pack.close() end
end)
