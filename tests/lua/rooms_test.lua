local H = require('harness')
local F = require('fakes')

local FILES = {
  ['data/script_data.json'] = '{"pieces":{"m:pack_m1:11:8":{"job":"police"},"m:pack_m1:11:9":{"job":"fire"},"m:pack_m1:4:3":{"hidden":true}}}',
}
for _, f in ipairs({ 'match_m', 'match_f', 'gloves_m', 'gear_m', 'handless_m', 'items' }) do FILES['data/' .. f .. '.json'] = '{}' end

local function setup(config)
  local pos, model = H.vec(0, 0, 0), H.joaat('mp_m_freemode_01')
  local e = H.new({ files = FILES, globals = { GetPlayerPed = function(s) return s end, GetEntityModel = function() return model end, GetEntityCoords = function() return pos end } })
  e.load('config.lua')
  e.Config.Rooms = { { job = 'police', minGrade = 1, onDutyOnly = true, coords = H.vec(0, 0, 0), radius = 2.0 }, { job = 'fire', coords = H.vec(100, 0, 0), radius = 2.0 } }
  e.Config.JobGroups = { police = { 'police' }, fire = { 'fire' } }
  e.Config.RoomPresets = { police = { { name = 'Patrol', model = 'm', pieces = { top = { 'pack_m1', 8, 0 }, pants = { '', 25, 0 }, undershirt = { '', 15, 0 }, hat = { '', 5, 1 } } },
    { name = 'Her', model = 'f', pieces = { top = { '', 1, 0 } } } } }
  if config then config(e.Config) end
  e.load('shared/locale.lua')
  e.load('shared/pieces.lua')
  e.load('shared/live.lua')
  e.load('server/guard.lua')
  local t = { e = e, db = F.db(e), inv = F.inventory(e), fw = F.framework(e), ui = F.ui(e) }
  e.Bridge = { framework = t.fw.impl, inventory = t.inv.impl, ui = t.ui.impl, onReady = function(fn) fn() end }
  e.load('server/worn.lua')
  e.Audit = { add = function() end, admin = function() return 'boss' end }
  e.load('server/rooms.lua')
  function t.move(x, z) pos = H.vec(x, 0, z or 0) end
  function t.model(m) model = H.joaat(m) end
  t.fw.jobs[1] = { name = 'police', grade = 2, onDuty = true }
  return t
end

local function look(over)
  local p = { ['11'] = { 'pack_m1', 8, 0 }, ['4'] = { '', 2, 0 }, ['p0'] = { '', -1, 0 } }
  for k, v in pairs(over or {}) do p[k] = v end
  return p
end

H.test('the room lists outfits, presets and the job groups', function()
  local t = setup()
  t.ui.call('roomSave', 1, 'Winter', look(), false)
  local d = t.ui.call('room', 1)
  H.eq(d.outfits, { { id = 1, name = 'Winter' } })
  H.eq(d.max, 10)
  H.eq(d.presets, { { name = 'Patrol' }, { name = 'Her', other = true } })
  H.eq(d.groups, { police = true })
end)

H.test('who may not use the room is told why', function()
  local t = setup()
  local function why() return (select(2, t.ui.call('room', 1))) end
  t.move(50)
  H.eq(why(), 'room_wrong_place')
  t.move(0, 20)
  H.eq(why(), 'room_wrong_place')
  t.move(0)
  t.fw.jobs[1].onDuty = false
  H.eq(why(), 'room_off_duty')
  t.fw.jobs[1].onDuty = true
  t.fw.jobs[1].grade = 0
  H.eq(why(), 'room_wrong_place')
  t.fw.jobs[1] = { name = 'taxi', grade = 5, onDuty = true }
  H.eq(why(), 'room_wrong_job')
  t.fw.jobs[1] = nil
  H.eq(why(), 'room_wrong_job')
end)

H.test('a room of another job does not count', function()
  local t = setup()
  t.move(100)
  H.eq(select(2, t.ui.call('room', 1)), 'room_wrong_place')
end)

H.test('every action checks the room', function()
  local t = setup()
  t.ui.call('roomSave', 1, 'A', look(), false)
  t.move(50)
  for _, c in ipairs({ { 'roomSave', 'B', look() }, { 'roomWear', 1 }, { 'roomPreset', 1 }, { 'roomRename', 1, 'C' }, { 'roomDelete', 1 } }) do
    H.no(t.ui.call(c[1], 1, c[2], c[3]), c[1])
  end
  H.eq(t.db.outfits[1].name, 'A')
end)

H.test('save and wear give the same pieces back', function()
  local t = setup()
  H.ok(t.ui.call('roomSave', 1, '  Winter   look ', look(), false))
  H.eq(t.db.outfits[1].name, 'Winter look')
  local d = t.ui.call('roomWear', 1, 1)
  H.eq(d.pieces['11'], { 'pack_m1', 8, 0 })
  H.eq(d.pieces['p0'], { '', -1, 0 })
end)

H.test('another character or job has no access to an outfit', function()
  local t = setup()
  t.ui.call('roomSave', 1, 'A', look(), false)
  t.fw.jobs[2] = { name = 'police', grade = 2, onDuty = true }
  for _, n in ipairs({ 'roomWear', 'roomDelete' }) do H.eq(select(2, t.ui.call(n, 2, 1)), 'room_notfound', n) end
  H.eq(select(2, t.ui.call('roomRename', 2, 1, 'x')), 'room_notfound')
  t.db.outfits[1].job = 'fire'
  H.eq(select(2, t.ui.call('roomWear', 1, 1)), 'room_notfound')
  for _, id in ipairs({ 0, -1, 1.5, 'x', {}, 99 }) do H.eq(select(2, t.ui.call('roomWear', 1, id)), 'room_notfound') end
end)

H.test('same name: refused, or replaced when asked', function()
  local t = setup()
  t.ui.call('roomSave', 1, 'A', look(), false)
  H.eq(select(2, t.ui.call('roomSave', 1, 'a', look(), false)), 'room_exists')
  H.ok(t.ui.call('roomSave', 1, 'A', look({ ['4'] = { '', 9, 0 } }), true))
  H.eq(t.db.outfits[1].pieces['4'], { '', 9, 0 })
  H.eq(t.db.outfits[2], nil)
end)

H.test('the limit holds', function()
  local t = setup(function(c) c.Outfits.max = 2 end)
  H.ok(t.ui.call('roomSave', 1, 'A', look(), false))
  H.ok(t.ui.call('roomSave', 1, 'B', look(), false))
  local ok, why, n = t.ui.call('roomSave', 1, 'C', look(), false)
  H.no(ok)
  H.eq({ why, n }, { 'room_limit', 2 })
end)

H.test('bad names and bad looks are refused', function()
  local t = setup()
  for _, n in ipairs({ '', '   ', ('x'):rep(31), ('x'):rep(300), 5, {}, '\xff\xfe' }) do H.eq(select(2, t.ui.call('roomSave', 1, n, look(), false)), 'room_name') end
  local bad = {
    'x', {}, { ['12'] = { '', 1, 0 } }, { ['0'] = { '', 1, 0 } }, { ['p3'] = { '', 1, 0 } }, { ['11'] = 'x' }, { ['11'] = { '', -1, 0 } },
    { ['11'] = { '', 4096, 0 } }, { ['11'] = { '', 1, 99 } }, { ['11'] = { 'a-b', 1, 0 } }, { ['11'] = { '', 1.5, 0 } }, { [11] = { '', 1, 0 } },
  }
  for i, b in ipairs(bad) do H.eq(select(2, t.ui.call('roomSave', 1, 'A', b, false)), 'room_invalid', 'look ' .. i) end
  H.eq(next(t.db.outfits), nil)
end)

H.test('pieces of other jobs and hidden pieces are left out', function()
  local t = setup()
  t.ui.call('roomSave', 1, 'A', look({ ['11'] = { 'pack_m1', 9, 0 }, ['4'] = { 'pack_m1', 3, 0 }, ['6'] = { '', 1, 0 } }), false)
  local p = t.db.outfits[1].pieces
  H.eq({ p['11'], p['4'] }, {})
  H.eq(p['6'], { '', 1, 0 })
end)

H.test('an outfit of the other model cannot be worn', function()
  local t = setup()
  t.ui.call('roomSave', 1, 'A', look(), false)
  t.model('mp_f_freemode_01')
  H.eq(select(2, t.ui.call('roomWear', 1, 1)), 'room_model')
  H.eq(t.ui.call('room', 1).outfits[1].other, true)
end)

H.test('presets: own job, own model', function()
  local t = setup()
  local d = t.ui.call('roomPreset', 1, 1)
  H.eq(d.pieces, { ['11'] = { 'pack_m1', 8, 0 }, ['4'] = { '', 25, 0 }, ['8'] = { '', 15, 0 }, ['p0'] = { '', 5, 1 } })
  H.eq(select(2, t.ui.call('roomPreset', 1, 2)), 'room_model')
  for _, i in ipairs({ 3, 0, 'x', {} }) do H.no(t.ui.call('roomPreset', 1, i)) end
end)

H.test('rename and delete', function()
  local t = setup()
  t.ui.call('roomSave', 1, 'A', look(), false)
  t.ui.call('roomSave', 1, 'B', look(), false)
  H.eq(select(2, t.ui.call('roomRename', 1, 1, 'b')), 'room_exists')
  H.ok(t.ui.call('roomRename', 1, 1, 'a'))
  H.ok(t.ui.call('roomRename', 1, 1, 'C'))
  H.eq(t.db.outfits[1].name, 'C')
  H.ok(t.ui.call('roomDelete', 1, 1))
  H.eq(t.db.outfits[1], nil)
end)

H.test('boss uniforms: a boss saves what they wear for a lowest grade; the room offers it to that grade and up', function()
  local t = setup()
  H.eq({ t.ui.call('uniformSave', 1, 'Patrol', 2, look()) }, { false, 'not_boss' })
  t.fw.jobs[1].boss = true
  H.ok(t.ui.call('uniformSave', 1, 'Night shift', 2, look({ ['11'] = { 'pack_m1', 8, 1 } })))
  H.ok(t.ui.call('uniformSave', 1, 'Chief', 5, look()))
  H.eq({ t.ui.call('uniformSave', 1, '', 0, look()) }, { false, 'room_name', 30 })
  H.eq({ t.ui.call('uniformSave', 1, 'Bad', 0, { x = 1 }) }, { false, 'room_invalid' })
  local list = t.ui.call('uniforms', 1)
  H.eq({ #list, list[1].name, list[1].minGrade, list[1].model }, { 2, 'Night shift', 2, 'm' })
  H.eq(t.ui.call('room', 1).presets, { { name = 'Patrol' }, { name = 'Her', other = true }, { name = 'Night shift' } })
  local worn = t.ui.call('roomPreset', 1, 3)
  H.eq({ worn.name, worn.pieces['11'] }, { 'Night shift', { 'pack_m1', 8, 1 } })
  H.eq({ t.ui.call('roomPreset', 1, 4) }, { false, 'room_notfound' })
end)

H.test('boss uniforms: only a boss of that job deletes one, and other jobs never see it', function()
  local t = setup()
  t.fw.jobs[1].boss = true
  local id = t.ui.call('uniformSave', 1, 'Night shift', 0, look())
  t.fw.jobs[1] = { name = 'fire', grade = 3, onDuty = true, boss = true }
  H.eq({ t.ui.call('uniformDelete', 1, id) }, { false, 'room_notfound' })
  H.eq(#t.ui.call('uniforms', 1), 0)
  t.fw.jobs[1] = { name = 'police', grade = 3, onDuty = true }
  H.eq({ t.ui.call('uniformDelete', 1, id) }, { false, 'not_boss' })
  t.fw.jobs[1].boss = true
  H.ok(t.ui.call('uniformDelete', 1, id))
  H.eq(#t.ui.call('uniforms', 1), 0)
end)
