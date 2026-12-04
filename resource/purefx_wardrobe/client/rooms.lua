local RELOAD_WAIT = 350
local busy = false

Rooms = {}

local function refused(why, ...)
  Bridge.ui.notify('error', why or 'failed', ...)
end

local function load()
  local data, why, extra = Bridge.ui.call('room')
  if type(data) == 'table' then return data end
  return nil, why, extra
end

function Rooms.open()
  if Menu.isOpen() then return false end
  local data, why, extra = load()
  if not data then
    refused(why, extra)
    return false
  end
  return Menu.open('room', { room = data })
end

local ACTS = {
  wear = function(d) return Bridge.ui.call('roomWear', d.id) end,
  preset = function(d) return Bridge.ui.call('roomPreset', d.index) end,
  save = function(d) return Bridge.ui.call('roomSave', d.name, Ped.look(), d.overwrite == true) end,
  rename = function(d) return Bridge.ui.call('roomRename', d.id, d.name) end,
  delete = function(d) return Bridge.ui.call('roomDelete', d.id) end,
  civil = function()
    Dress.civil()
    Menu.roomIsCivil()
    return true
  end,
}

local function run(d)
  if Bridge.framework.isBusy() then return false, 'not_now' end
  local res, why, extra = ACTS[d.act](d)
  if type(res) == 'table' then
    Dress.uniform(res.pieces)
    return true
  end
  return res == true, why, extra
end

RegisterNUICallback('locker', function(d, cb)
  if Menu.mode ~= 'room' or busy or not ACTS[d.act] then cb({ ok = false }) return end
  busy = true
  local ok, why, extra = run(d)
  Wait(RELOAD_WAIT)
  local data = load()
  busy = false
  cb({ ok = ok, message = not ok and L(why or 'failed', extra) or nil, locker = data and { outfits = data.outfits, max = data.max, presets = data.presets } or nil })
end)

Bridge.onReady(function()
  local spots = {}
  local function build()
    for _, spot in ipairs(spots) do spot.remove() end
    spots = {}
    for i, r in ipairs(Live.rooms()) do
      spots[i] = Bridge.ui.spot({
        id = 'room' .. i, coords = r.coords, radius = r.radius, label = r.label or L('room'), icon = 'door-open',
        canUse = function()
          local job = Bridge.framework.getJob()
          return not Menu.isOpen() and Menu.ready and job ~= nil and job.name == r.job and not IsPedInAnyVehicle(PlayerPedId(), false)
        end,
        onUse = Rooms.open,
      })
    end
  end
  local function marks()
    local job, blips = Bridge.framework.getJob(), {}
    for _, r in ipairs(Live.rooms()) do
      if r.blip and job and job.name == r.job then blips[#blips + 1] = { coords = r.coords, label = r.label or L('room'), look = r.blip } end
    end
    Bridge.ui.blips(blips, 'room')
  end
  build()
  marks()
  Live.onChange('room', function()
    build()
    marks()
  end)
  Bridge.framework.onJob(marks)
  Bridge.framework.onLoaded(marks)
end)
