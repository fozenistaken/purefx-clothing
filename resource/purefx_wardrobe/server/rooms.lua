local REACH, HEIGHT = 4.0, 5.0
local PARTS = {}
for _, c in ipairs({ 1, 3, 4, 5, 6, 7, 8, 9, 10, 11 }) do PARTS[tostring(c)] = 0 end
for _, a in ipairs({ 0, 1, 2, 6, 7 }) do PARTS['p' .. a] = -1 end

local NAMED = { undershirt = '8', arms = '3' }
for _, s in ipairs(Config.WornSlots) do NAMED[s.key] = Pieces.partOf(s) end

local allowed = {}

Rooms = {}

function Rooms.allow(src, minutes) allowed[src] = GetGameTimer() + minutes * 60000 end

local function roomFor(src)
  local job = Bridge.framework.getJob(src)
  if job and (allowed[src] or 0) >= GetGameTimer() then return job.name end
  local pos, anyRoom, offDuty = GetEntityCoords(GetPlayerPed(src)), false, false
  for _, r in ipairs(Live.rooms()) do
    if Bridge.framework.hasJob(src, r.job, 0, false) then
      anyRoom = true
      local d = pos - r.coords.xyz
      local near = math.sqrt(d.x * d.x + d.y * d.y) <= r.radius + REACH and math.abs(d.z) <= HEIGHT
      if near and Bridge.framework.hasJob(src, r.job, r.minGrade, false) then
        if Bridge.framework.hasJob(src, r.job, r.minGrade, r.onDutyOnly) then return r.job end
        offDuty = true
      end
    end
  end
  if offDuty then return nil, 'room_off_duty' end
  if not job or not anyRoom then return nil, 'room_wrong_job' end
  return nil, 'room_wrong_place'
end

function Rooms.cleanName(name)
  if type(name) ~= 'string' or #name > 200 then return nil end
  name = name:gsub('%c', ' '):gsub('%s+', ' '):match('^%s*(.-)%s*$')
  local len = utf8.len(name)
  return len and len >= 1 and len <= Config.Outfits.nameLength and name or nil
end

local function cleanLook(g, look, groups)
  if type(look) ~= 'table' then return nil end
  local out, any = {}, false
  for part, v in pairs(look) do
    local low = PARTS[part]
    if not low or type(v) ~= 'table' then return nil end
    local coll, li, tex = Pieces.coll(v[1]), Pieces.whole(v[2], low, 4095), Pieces.whole(v[3], 0, 25)
    if not coll or not li or not tex then return nil end
    local job = li >= 0 and Pieces.jobGroup(g, part, coll, li)
    if li < 0 or (not Pieces.hidden(g, part, coll, li, tex) and (not job or groups[job])) then
      out[part] = { coll, li, tex }
      any = true
    end
  end
  return any and out or nil
end

local function presetLook(preset)
  local out = {}
  for name, v in pairs(preset.pieces) do
    if NAMED[name] then out[NAMED[name]] = { v[1], v[2], v[3] or 0 } end
  end
  return out
end

local function byName(list, name)
  for _, o in ipairs(list) do
    if o.name:lower() == name:lower() then return o end
  end
end

local function action(fn)
  return function(src, ...)
    local charId = Bridge.framework.getCharId(src)
    if not charId then return false, 'failed' end
    local job, why = roomFor(src)
    if not job then return false, why end
    local args = table.pack(...)
    local res = table.pack(Guard.lock(src, function() return fn(src, charId, job, table.unpack(args, 1, args.n)) end))
    if not res[1] then return false, res[2] end
    return table.unpack(res, 2, res.n)
  end
end

local function presetsFor(src, job)
  local out = {}
  for _, p in ipairs(Config.RoomPresets[job] or {}) do out[#out + 1] = { name = p.name, model = p.model, pieces = presetLook(p) } end
  local mine = Bridge.framework.getJob(src)
  local grade = mine and mine.name == job and mine.grade or 0
  for _, u in ipairs(DB.uniforms(job)) do
    if u.minGrade <= grade then out[#out + 1] = { name = u.name, model = u.model, pieces = u.pieces, uniform = true } end
  end
  return out
end

local function boss(fn)
  return function(src, ...)
    local job = Bridge.framework.getJob(src)
    if not job or not Bridge.framework.getCharId(src) then return false, 'failed' end
    if not job.boss then return false, 'not_boss' end
    local args = table.pack(...)
    local res = table.pack(Guard.lock(src, function() return fn(src, job.name, table.unpack(args, 1, args.n)) end))
    if not res[1] then return false, res[2] end
    return table.unpack(res, 2, res.n)
  end
end

local function own(charId, job, id)
  id = Pieces.whole(id, 1, 2147483647)
  local o = id and DB.outfit(id)
  return o and o.charId == charId and o.job == job and o or nil
end

Bridge.onReady(function()
  Bridge.framework.onUnloaded(function(src) allowed[src] = nil end)

  Bridge.ui.register('room', { rate = 300 }, action(function(src, charId, job)
    local g, outfits, presets = Worn.genderOf(src), {}, {}
    for _, o in ipairs(DB.outfits(charId, job)) do
      outfits[#outfits + 1] = { id = o.id, name = o.name, other = o.model ~= g or nil }
    end
    for _, p in ipairs(presetsFor(src, job)) do
      presets[#presets + 1] = { name = p.name, other = p.model ~= g or nil }
    end
    return { outfits = outfits, max = Config.Outfits.max, presets = presets, groups = Pieces.groupsOf(job) }
  end))

  Bridge.ui.register('roomSave', { rate = 1000 }, action(function(src, charId, job, name, look, overwrite)
    name = Rooms.cleanName(name)
    if not name then return false, 'room_name', Config.Outfits.nameLength end
    local g = Worn.genderOf(src)
    local pieces = cleanLook(g, look, Pieces.groupsOf(job))
    if not pieces then return false, 'room_invalid' end
    local list = DB.outfits(charId, job)
    local same = byName(list, name)
    if same then
      if overwrite ~= true then return false, 'room_exists' end
      DB.outfitUpdate(same.id, g, pieces)
      return true
    end
    if #list >= Config.Outfits.max then return false, 'room_limit', Config.Outfits.max end
    DB.outfitAdd(charId, job, name, g, pieces)
    return true
  end))

  Bridge.ui.register('roomWear', { rate = 500 }, action(function(src, charId, job, id)
    local o = own(charId, job, id)
    if not o then return false, 'room_notfound' end
    local g = Worn.genderOf(src)
    if o.model ~= g then return false, 'room_model' end
    return { name = o.name, pieces = cleanLook(g, o.pieces, Pieces.groupsOf(job)) or {} }
  end))

  Bridge.ui.register('roomPreset', { rate = 500 }, action(function(src, _, job, index)
    local p = presetsFor(src, job)[Pieces.whole(index, 1, 1000) or 0]
    if not p then return false, 'room_notfound' end
    local g = Worn.genderOf(src)
    if p.model ~= g then return false, 'room_model' end
    return { name = p.name, pieces = p.uniform and (cleanLook(g, p.pieces, Pieces.groupsOf(job)) or {}) or p.pieces }
  end))

  Bridge.ui.register('uniforms', { rate = 500 }, boss(function(_, job)
    local out = {}
    for i, u in ipairs(DB.uniforms(job)) do out[i] = { id = u.id, name = u.name, minGrade = u.minGrade, model = u.model } end
    return out
  end))

  Bridge.ui.register('uniformSave', { rate = 1000 }, boss(function(src, job, name, minGrade, look)
    name = Rooms.cleanName(name)
    if not name then return false, 'room_name', Config.Outfits.nameLength end
    local g = Worn.genderOf(src)
    local pieces = cleanLook(g, look, Pieces.groupsOf(job))
    if not pieces then return false, 'room_invalid' end
    local list = DB.uniforms(job)
    if #list >= Config.Outfits.max then return false, 'room_limit', Config.Outfits.max end
    local id = DB.uniformAdd(job, name, g, Pieces.whole(minGrade, 0, 1000) or 0, pieces)
    if id then Audit.add(Audit.admin(src), 'uniformSave', { n = 2, job, name }) end
    return id or false
  end))

  Bridge.ui.register('uniformDelete', { rate = 500 }, boss(function(src, job, id)
    local u = DB.uniform(Pieces.whole(id, 1, 2147483647) or 0)
    if not u or u.job ~= job then return false, 'room_notfound' end
    Audit.add(Audit.admin(src), 'uniformDelete', { n = 2, job, u.name })
    return DB.uniformDelete(u.id)
  end))

  Bridge.ui.register('roomRename', { rate = 500 }, action(function(_, charId, job, id, name)
    local o = own(charId, job, id)
    if not o then return false, 'room_notfound' end
    name = Rooms.cleanName(name)
    if not name then return false, 'room_name', Config.Outfits.nameLength end
    local same = byName(DB.outfits(charId, job), name)
    if same and same.id ~= o.id then return false, 'room_exists' end
    return DB.outfitRename(o.id, name)
  end))

  Bridge.ui.register('roomDelete', { rate = 500 }, action(function(_, charId, job, id)
    local o = own(charId, job, id)
    if not o then return false, 'room_notfound' end
    return DB.outfitDelete(o.id)
  end))
end)
