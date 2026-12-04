local PROPS = { 0, 1, 2, 6, 7 }
local MODEL = { m = 'mp_m_freemode_01', f = 'mp_f_freemode_01' }
local CODE_CHARS, CODE_LENGTH, CODE_TRIES = 'ABCDEFGHJKLMNPQRSTUVWXYZ23456789', 10, 20
local MAX_JSON = { components = 1500, props = 1000 }
local UNLOCKED = { list = true, wear = true }

Outfits = {}

local function int(v, low, high, default) return Pieces.whole(v, low, high) or default end

local function byId(list, key)
  local out = {}
  for _, x in ipairs(type(list) == 'table' and list or {}) do
    if type(x) == 'table' and math.type(x[key]) == 'integer' then out[x[key]] = x end
  end
  return out
end

local function build(src, comps, props)
  local c, p, worn = byId(comps, 'component_id'), byId(props, 'prop_id'), Worn.slots(src) or {}
  local C, P, at = {}, {}, {}
  for i = 0, 11 do
    local x = c[i] or {}
    C[i + 1] = { component_id = i, drawable = int(x.drawable, 0, 4095, 0), texture = int(x.texture, 0, 255, 0) }
    at['c' .. i] = C[i + 1]
  end
  for i, a in ipairs(PROPS) do
    local x = p[a] or {}
    P[i] = { prop_id = a, drawable = int(x.drawable, -1, 4095, -1), texture = int(x.texture, 0, 255, 0) }
    at['p' .. a] = P[i]
  end
  for _, def in ipairs(Config.WornSlots) do
    local piece, e = worn[def.key], at[def.prop and 'p' .. def.prop or 'c' .. def.comp]
    if piece and e then e.slot, e.collection, e['local'], e.texture = def.key, piece.coll, piece.li, piece.tex
    elseif e and not e.slot then e.slot = def.key end
  end
  return C, P
end

local function slotOf(entry)
  for _, def in ipairs(Config.WornSlots) do
    if entry.slot == def.key then return def end
  end
  for _, def in ipairs(Config.WornSlots) do
    if (entry.prop_id ~= nil and def.prop == entry.prop_id) or (entry.component_id ~= nil and def.comp == entry.component_id) then return def end
  end
end

function Outfits.wanted(o, g)
  local out, off = {}, Config.Off[g] or {}
  for _, list in ipairs({ o.components, o.props }) do
    for _, e in ipairs(type(list) == 'table' and list or {}) do
      local def = type(e) == 'table' and slotOf(e)
      if def and not out[def.key] then
        if e.slot then
          if Pieces.validColl(e.collection) and math.type(e['local']) == 'integer' then out[def.key] = { e.collection, e['local'], int(e.texture, 0, 25, 0) } end
        elseif math.type(e.drawable) == 'integer' and e.drawable >= 0 and (def.prop or e.drawable ~= off[def.comp]) then
          out[def.key] = { '', e.drawable, int(e.texture, 0, 25, 0) }
        end
      end
    end
  end
  return out
end

local function listOf(src)
  local out, model = {}, MODEL[Worn.genderOf(src)]
  for i, o in ipairs(DB.pOutfits(Bridge.framework.getCharId(src))) do out[i] = { id = o.id, name = o.outfitname, other = o.model ~= model or nil } end
  return { outfits = out, max = Config.PersonalOutfits.max }
end

local function done(src, ok)
  if not ok then return false, 'failed' end
  return listOf(src)
end

local function mine(src, id)
  local o = DB.pOutfit(int(id, 1, 2147483647, 0))
  return o and o.citizenid == Bridge.framework.getCharId(src) and o or nil
end

local function code()
  for _ = 1, CODE_TRIES do
    local out = {}
    for i = 1, CODE_LENGTH do
      local n = math.random(#CODE_CHARS)
      out[i] = CODE_CHARS:sub(n, n)
    end
    local c = table.concat(out)
    if not DB.pOutfitByCode(c) then return c end
  end
end

local function save(src, name, comps, props, overwrite)
  name = Rooms.cleanName(name)
  if not name then return false, 'room_name', Config.Outfits.nameLength end
  local cid, model = Bridge.framework.getCharId(src), MODEL[Worn.genderOf(src)]
  local C, P = build(src, comps, props)
  if #json.encode(C) > MAX_JSON.components or #json.encode(P) > MAX_JSON.props then return false, 'outfit_big' end
  local list = DB.pOutfits(cid)
  for _, o in ipairs(list) do
    if o.outfitname:lower() == name:lower() and o.model == model then
      if overwrite ~= true then return false, 'room_exists' end
      return done(src, DB.pOutfitUpdate(o.id, C, P))
    end
  end
  if #list >= Config.PersonalOutfits.max then return false, 'room_limit', Config.PersonalOutfits.max end
  return done(src, DB.pOutfitAdd(cid, name, model, C, P) ~= nil)
end

local ACTS = {
  list = listOf,
  save = save,
  wear = function(src, id)
    local o = mine(src, id)
    if not o then return false, 'room_notfound' end
    local g = Worn.genderOf(src)
    if o.model ~= MODEL[g] then return false, 'room_model' end
    return { missing = Worn.wearOutfit(src, Outfits.wanted(o, g)) }
  end,
  rename = function(src, id, name)
    local o = mine(src, id)
    name = Rooms.cleanName(name)
    if not o then return false, 'room_notfound' end
    if not name then return false, 'room_name', Config.Outfits.nameLength end
    return done(src, DB.pOutfitRename(o.id, name))
  end,
  delete = function(src, id)
    local o = mine(src, id)
    if not o then return false, 'room_notfound' end
    return done(src, DB.pOutfitDelete(o.id))
  end,
  code = function(src, id)
    local o = mine(src, id)
    if not o then return false, 'room_notfound' end
    local c = DB.pOutfitCode(o.id) or code()
    if not c then return false, 'failed' end
    if not DB.pOutfitCode(o.id) then DB.pOutfitCodeAdd(o.id, c) end
    return { code = c }
  end,
  import = function(src, c, name)
    local o = type(c) == 'string' and #c <= 20 and DB.pOutfitByCode(c:upper())
    if not o then return false, 'outfit_code' end
    name = Rooms.cleanName(name) or o.outfitname
    local cid = Bridge.framework.getCharId(src)
    local list = DB.pOutfits(cid)
    if #list >= Config.PersonalOutfits.max then return false, 'room_limit', Config.PersonalOutfits.max end
    for _, x in ipairs(list) do
      if x.outfitname:lower() == name:lower() and x.model == o.model then return false, 'room_exists' end
    end
    return done(src, DB.pOutfitAdd(cid, name, o.model, o.components, o.props) ~= nil)
  end,
}

Bridge.onReady(function()
  Bridge.ui.register('outfits', { rate = 300 }, function(src, act, ...)
    local fn = type(act) == 'string' and ACTS[act]
    if not fn or not Bridge.framework.getCharId(src) then return false, 'failed' end
    if UNLOCKED[act] then return fn(src, ...) end
    local args = table.pack(...)
    local ok, a, b, c = Guard.lock(src, function() return fn(src, table.unpack(args, 1, args.n)) end)
    if not ok then return false, a end
    return a, b, c
  end)
end)
