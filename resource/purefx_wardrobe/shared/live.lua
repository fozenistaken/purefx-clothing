local KINDS = { 'piece', 'store', 'room', 'setting', 'sale', 'barber', 'surgeon', 'tattoo' }

local function slotList(v)
  if type(v) ~= 'table' or #v > #Config.WornSlots then return false end
  for _, key in ipairs(v) do
    if type(key) ~= 'string' or not Pieces.SLOT[key] then return false end
  end
  return true
end

local function jobLists(v)
  if type(v) ~= 'table' then return false end
  for group, jobs in pairs(v) do
    if type(group) ~= 'string' or #group > 20 or type(jobs) ~= 'table' then return false end
    for _, job in ipairs(jobs) do
      if type(job) ~= 'string' or #job > 40 then return false end
    end
  end
  return true
end

function Pieces.blip(v)
  if type(v) ~= 'table' or not Pieces.whole(v.sprite, 1, 1000) or not Pieces.whole(v.colour, 0, 85) then return nil end
  local scale = type(v.scale) == 'number' and v.scale >= 0.3 and v.scale <= 2.0 and v.scale + 0.0 or nil
  return scale and { sprite = math.tointeger(v.sprite), colour = math.tointeger(v.colour), scale = scale } or nil
end

local function payList(v)
  local known, seen = { cash = true, bank = true }, {}
  if type(v) ~= 'table' or #v == 0 or #v > 2 then return false end
  for _, a in ipairs(v) do
    if not known[a] or seen[a] then return false end
    seen[a] = true
  end
  return true
end

local MAX_PRESETS = 30

local function short(v, most)
  local len = type(v) == 'string' and utf8.len(v)
  return len and len >= 1 and len <= most and not v:find('%c') or false
end

local function presetPieces(v)
  if type(v) ~= 'table' or next(v) == nil then return false end
  for name, x in pairs(v) do
    if not Pieces.SLOT[name] and name ~= 'undershirt' and name ~= 'arms' then return false end
    if type(x) ~= 'table' or not Pieces.validColl(x[1]) or not Pieces.whole(x[2], 0, 4095) or (x[3] ~= nil and not Pieces.whole(x[3], 0, 25)) then return false end
  end
  return true
end

local function presetLists(v)
  if type(v) ~= 'table' then return false end
  for job, list in pairs(v) do
    if type(job) ~= 'string' or #job > 40 or type(list) ~= 'table' or #list > MAX_PRESETS then return false end
    for _, p in ipairs(list) do
      if type(p) ~= 'table' or not short(p.name, 40) or (p.model ~= 'm' and p.model ~= 'f') or not presetPieces(p.pieces) then return false end
    end
  end
  return true
end

local function categoryList(v)
  local seen = {}
  if type(v) ~= 'table' or #v > #Config.Categories then return false end
  for _, c in ipairs(v) do
    if type(c) ~= 'table' or not Pieces.CAT[c.key] or seen[c.key] then return false end
    if c.label ~= nil and not short(c.label, 40) then return false end
    if c.cam ~= nil and not Config.Cameras[c.cam] then return false end
    if (c.off ~= nil and type(c.off) ~= 'boolean') or (c.keep ~= nil and type(c.keep) ~= 'boolean') then return false end
    seen[c.key] = true
  end
  return true
end

local function categories()
  local out = {}
  for i, c in ipairs(Config.Categories) do out[i] = { key = c.key, label = c.label, cam = c.cam, keep = c.keep == true, off = c.off == true } end
  return out
end

local plain = categories()

local function setCategories(list)
  local order, seen = {}, {}
  for _, c in ipairs(plain) do
    local to = Pieces.CAT[c.key]
    to.label, to.cam, to.keep, to.off = c.label, c.cam, c.keep or nil, c.off or nil
  end
  local function add(key)
    if seen[key] then return end
    seen[key] = true
    order[#order + 1] = Pieces.CAT[key]
    order[#order].order = #order
  end
  for _, c in ipairs(list) do
    local to = Pieces.CAT[c.key]
    for _, field in ipairs({ 'label', 'cam', 'keep', 'off' }) do
      if c[field] ~= nil then to[field] = c[field] or nil end
    end
    add(c.key)
  end
  for _, c in ipairs(plain) do add(c.key) end
  Config.Categories = order
end

local SETTINGS = {
  starterEnabled = { get = function() return Config.Starter.enabled end, set = function(v) Config.Starter.enabled = v end, ok = function(v) return type(v) == 'boolean' end },
  starterRequired = { get = function() return Config.Starter.required end, set = function(v) Config.Starter.required = v end, ok = slotList },
  defaultPrice = { get = function() return Config.DefaultPrice end, set = function(v) Config.DefaultPrice = v end, ok = function(v) return Pieces.whole(v, 0, 10000000) ~= nil end },
  itemWeight = { get = function() return Config.ItemWeight end, set = function(v) Config.ItemWeight = v end, ok = function(v) return Pieces.whole(v, 0, 5000) ~= nil end },
  blip = { get = function() return Config.Blip end, set = function(v) Config.Blip = v end, ok = function(v) return v == false or Pieces.blip(v) ~= nil end },
  payWith = { get = function() return Config.PayWith end, set = function(v) Config.PayWith = v end, ok = payList },
  maxBasket = { get = function() return Config.MaxBasket end, set = function(v) Config.MaxBasket = v end, ok = function(v) return Pieces.whole(v, 1, 100) ~= nil end },
  maxOwned = { get = function() return Config.MaxOwned end, set = function(v) Config.MaxOwned = v end, ok = function(v) return Pieces.whole(v, 1, 1000) ~= nil end },
  roomPresets = { get = function() return Config.RoomPresets end, set = function(v) Config.RoomPresets = v end, ok = presetLists },
  categories = { get = categories, set = setCategories, ok = categoryList },
  giveShows = { get = function() return Config.GiveShows end, set = function(v) Config.GiveShows = v end, ok = function(v) return v == 'id' or v == 'name' end },
  jobGroups = { get = function() return Config.JobGroups end, set = function(v) Config.JobGroups = v end, ok = jobLists },
}

local base, data, watching = {}, {}, {}
for name, s in pairs(SETTINGS) do base[name] = s.get() end
for _, kind in ipairs(KINDS) do data[kind] = {} end

Live = {}

function Live.get(kind, id) return data[kind][id] end

function Live.all(kind) return data[kind] end

function Live.setting(name) return SETTINGS[name] end

function Live.settings()
  local out = {}
  for name, s in pairs(SETTINGS) do out[name] = s.get() end
  return out
end

function Live.onChange(kind, fn)
  watching[kind] = watching[kind] or {}
  table.insert(watching[kind], fn)
end

local function changed(kind)
  if kind == 'piece' then Pieces.setLive(data.piece) end
  if kind == 'setting' then
    for name, s in pairs(SETTINGS) do
      local x = data.setting[name]
      if x then s.set(x.value) else s.set(base[name]) end
    end
  end
  for _, fn in ipairs(watching[kind] or {}) do fn() end
end

function Live.put(kind, id, row)
  if not data[kind] then return end
  data[kind][id] = row
  changed(kind)
end

function Live.putMany(kind, rows)
  if not data[kind] then return end
  for id, row in pairs(rows) do data[kind][id] = row or nil end
  changed(kind)
end

function Live.putAll(all)
  for _, kind in ipairs(KINDS) do
    data[kind] = type(all[kind]) == 'table' and all[kind] or {}
    changed(kind)
  end
end

local function place(id, x)
  local out = {}
  for k, v in pairs(x) do out[k] = v end
  out.id = id
  out.coords = vector3(x.coords.x + 0.0, x.coords.y + 0.0, x.coords.z + 0.0)
  return out
end

local function places(list, kind, all)
  local out, seen, ids = {}, {}, {}
  for _, p in ipairs(list) do
    local id = ('config:%.1f,%.1f,%.1f'):format(p.coords.x, p.coords.y, p.coords.z)
    seen[id] = true
    local x = data[kind][id]
    if not x then
      out[#out + 1] = place(id, p)
    elseif not x.removed then
      out[#out + 1] = place(id, x)
      out[#out].changed = true
    elseif all then
      out[#out + 1] = place(id, p)
      out[#out].removed = true
    end
  end
  for id, x in pairs(data[kind]) do
    if not seen[id] and not x.removed then ids[#ids + 1] = id end
  end
  table.sort(ids)
  for _, id in ipairs(ids) do
    out[#out + 1] = place(id, data[kind][id])
    out[#out].changed = id:sub(1, 7) ~= 'script:' or nil
  end
  return out
end

function Live.stores(all) return places(Config.Stores, 'store', all == true) end

function Live.rooms(all) return places(Config.Rooms, 'room', all == true) end

function Live.shops(kind, all) return places(Config.Shops[kind].places, kind, all == true) end
