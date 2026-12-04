local H = require('harness')

local CONFIG = [[
Config = {}
Config.OnDutyOnlyClothingRooms = true
local room = { vector2(1, 1), vector2(2, 2) }
Config.Stores = {
  { type = "clothing", coords = vector4(10.0, 20.0, 30.0, 90.0), size = vector3(4, 4, 4), showBlip = true },
  { type = "barber", coords = vector4(100.0, 0.0, 30.0, 0.0), size = vector3(30, 2, 4), showBlip = false },
  { type = "tattoo", coords = vector4(200.0, 0.0, 30.0, 0.0) },
  { type = "surgeon", coords = vector4(300.0, 0.0, 30.0, 0.0), size = vector3(1, 1, 1), job = "ambulance" },
  { type = "clothing", coords = vector4(400.5, 0.0, 30.0, 0.0), size = vector3(4, 4, 4) },
  { type = "boutique", coords = vector4(500.0, 0.0, 30.0, 0.0) },
}
Config.ClothingRooms = {
  { job = "police", coords = vector4(-5.0, 5.0, 30.0, 0.0), size = vector3(6, 6, 4), usePoly = true, points = room },
  { gang = "ballas", coords = vector4(-50.0, 5.0, 30.0, 0.0) },
}
Config.PlayerOutfitRooms = { { coords = vector4(0.0, 0.0, 0.0, 0.0), citizenIDs = { "A" } } }
]]

local function server(files)
  local calls, notes = {}, {}
  local e = H.new({ files = files, globals = { vector2 = H.vec, MySQL = {} } })
  e.Config = { Locale = 'en' }
  e.load('shared/locale.lua')
  e.load('shared/look.lua')
  e.load('server/convert.lua')
  local commands = {}
  e.Bridge = { names = { framework = 'qbox' }, onReady = function(fn) fn() end, framework = { isAdmin = function(src) return src == 9 end },
    ui = { command = function(n, o, fn) commands[n] = fn end, notify = function(src, kind, k, ...) notes[#notes + 1] = { k, ... } end } }
  e.Audit = { add = function() end, admin = function() return 'admin' end }
  e.Live = {
    stores = function() return { { id = 's1', coords = H.vec(400.0, 0.0, 30.0) } } end,
    rooms = function() return {} end,
    shops = function() return {} end,
  }
  e.Api = { call = function(name, opts, id, data) calls[#calls + 1] = { name, opts.by, id, data } return 'new' end }
  e.load('server/import.lua')
  e.load = load
  return e, calls, notes, function(src, mode) commands.importlooks(src, { mode = mode }) end
end

H.test('places: the check lists what illenium has and what PureFX would add, and adds nothing', function()
  local _, calls, notes, run = server({ ['shared/config.lua'] = CONFIG })
  run(9, 'places')
  H.eq(notes[1], { 'import_places', 4, 1, 1, 1, 0, 1, 1, 2, 1, 1 })
  H.eq(#calls, 0)
end)

H.test('places: run adds the new places through the admin calls with radius and marker, and keeps what exists', function()
  local _, calls, notes, run = server({ ['shared/config.lua'] = CONFIG })
  run(9, 'placesrun')
  H.eq(#calls, 4)
  H.eq({ calls[1][1], calls[1][2], calls[1][3], calls[1][4].coords.x, calls[1][4].radius, calls[1][4].blip }, { 'setStore', 9, nil, 10.0, 2.0, nil })
  H.eq({ calls[2][1], calls[2][4].radius, calls[2][4].blip }, { 'setBarber', 10.0, false })
  H.eq({ calls[3][1], calls[3][4].radius }, { 'setTattoo', 3.0 })
  H.eq({ calls[4][1], calls[4][4].job, calls[4][4].onDutyOnly, calls[4][4].radius }, { 'setRoom', 'police', true, 3.0 })
  H.eq(notes[#notes][1], 'import_places_done')
end)

H.test('places: without illenium-appearance there is nothing to read', function()
  local _, calls, notes, run = server({ ['shared/config.lua'] = false })
  run(9, 'places')
  H.eq({ notes[1][1], #calls }, { 'import_no_illenium', 0 })
end)
