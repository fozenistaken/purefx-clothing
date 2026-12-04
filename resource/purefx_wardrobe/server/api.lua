local RES = GetCurrentResourceName()
local VERSION = 1
local MAX_COORD, MAX_HOURS, MAX_MINUTES, LOG_PAGE, MAX_PIECES, MAX_PRICE = 20000.0, 24 * 90, 240, 200, 500, 10000000
local EVERY_JOB = setmetatable({}, { __index = function() return true end })

local PLAYER = { wear = true, takeOff = true, takeOffAll = true, give = true, take = true, openStore = true, openRoom = true, openScreen = true, openInventory = true }

local calls = {}

Api = {}

local function whoIs(opts)
  local by = type(opts) == 'table' and opts.by or nil
  if by == nil then return ('script %s'):format(GetInvokingResource() or RES) end
  if math.type(by) ~= 'integer' or not Bridge.framework.isAdmin(by) then return nil end
  return Audit.admin(by)
end

function Api.call(name, opts, ...)
  local def = calls[name]
  if not def then return false, 'unknown' end
  if not def.change then return def.fn(...) end
  if Bridge.closed then return false, 'not_now' end
  local who = whoIs(opts)
  if not who then return false, 'not_allowed' end
  local args = table.pack(...)
  local target = PLAYER[name] and math.type(args[1]) == 'integer' and args[1] or nil
  local person = target and Audit.person(target)
  if type(opts) == 'table' and opts.char ~= nil and person and person.char ~= opts.char then return false, 'player' end
  local ok, why, note = def.fn(...)
  local onOther = target and type(opts) == 'table' and opts.by ~= nil and opts.by ~= target
  if ok and (def.log or onOther) then Audit.add(who, name, args, person, note) end
  return ok, why
end

local function define(name, args, how, fn)
  calls[name] = { fn = fn, args = args, change = how ~= 'read', log = how == 'change' }
  exports(name, function(...)
    local list = table.pack(...)
    return Api.call(name, list[args + 1], table.unpack(list, 1, args))
  end)
end

local function here(src)
  return math.type(src) == 'integer' and Bridge.framework.getCharId(src) ~= nil
end

local function text(v, most)
  if type(v) ~= 'string' or #v > most * 4 then return nil end
  v = v:gsub('%c', ' '):match('^%s*(.-)%s*$')
  local len = utf8.len(v)
  return len and len >= 1 and len <= most and v or nil
end

local function copy(v)
  if type(v) ~= 'table' then return v end
  local out = {}
  for k, x in pairs(v) do out[k] = copy(x) end
  return out
end

define('apiVersion', 0, 'read', function() return VERSION end)

define('getWorn', 1, 'read', function(src) return here(src) and copy(Worn.slots(src)) or nil end)

define('getClothes', 1, 'read', function(src) return here(src) and Bridge.inventory.list(src) or nil end)

define('getSlots', 0, 'read', function() return copy(Config.WornSlots) end)

define('getCategories', 0, 'read', function() return copy(Config.Categories) end)

define('getPiece', 1, 'read', function(ref)
  local p = Pieces.ref(ref)
  if not p then return nil end
  local tex = p.tex or 0
  local out = Pieces.about(p.g, p.cat, p.coll, p.li, tex)
  out.key, out.price = p.key, Prices.of(p.g, p.cat, p.coll, p.li, tex)
  out.changes = copy(Live.get('piece', p.key))
  return out
end)

define('getPrice', 1, 'read', function(ref)
  local p = Pieces.ref(ref)
  return p and Prices.of(p.g, p.cat, p.coll, p.li, p.tex or 0) or nil
end)

define('getPlayers', 0, 'read', function()
  local out = {}
  for _, src in ipairs(Bridge.framework.players()) do
    out[#out + 1] = { src = src, name = Bridge.framework.getName(src), char = Bridge.framework.getCharId(src), g = Worn.genderOf(src) }
  end
  table.sort(out, function(a, b) return a.src < b.src end)
  return out
end)

define('getPrices', 0, 'read', function() return copy(Prices.all()) end)

define('getStores', 1, 'read', Live.stores)

define('getRooms', 1, 'read', Live.rooms)

define('getChanges', 0, 'read', function() return copy(Live.all('piece')) end)

define('getSales', 0, 'read', function() return copy(Live.all('sale')) end)

define('getSettings', 0, 'read', function() return copy(Live.settings()) end)

define('getLog', 2, 'read', function(before, most)
  return DB.audit(Pieces.whole(before, 1, 2147483647), Pieces.whole(most, 1, LOG_PAGE) or LOG_PAGE)
end)

define('getStatus', 0, 'read', function()
  local moves = Remap.status()
  return { version = VERSION, bridges = copy(Bridge.names), open = not Bridge.closed, why = Bridge.closed and (moves.why or 'starting') or nil, moves = moves }
end)

define('wear', 2, 'act', function(src, slot)
  if not here(src) then return false, 'player' end
  return Worn.wear(src, slot)
end)

define('takeOff', 2, 'act', function(src, slot)
  local def = Config.WornSlots[slot] or Pieces.SLOT[slot]
  if not def or not here(src) then return false, 'failed' end
  return Worn.takeOff(src, def.key)
end)

define('takeOffAll', 1, 'act', function(src)
  if not here(src) then return false, 'player' end
  return Worn.strip(src)
end)

define('give', 3, 'change', function(src, ref, wear)
  local p = Pieces.ref(ref)
  if not here(src) then return false, 'player' end
  local piece = p and Pieces.clean(p.g, { cat = p.cat, coll = p.coll, li = p.li, tex = p.tex or 0, shirt = p.shirt, shirtTex = p.shirtTex }, EVERY_JOB)
  if not piece then return false, 'piece' end
  if not Guard.before('give', src, piece) then return false, 'cancelled' end
  local ok, uid, why = Guard.lock(src, function()
    if not Records.save({ Store.mint(piece) }) then return false, 'failed' end
    local done, no = Worn.give(src, piece, wear == true)
    if not done then Records.drop({ piece }) end
    return done, no
  end)
  if not ok then return false, uid end
  if uid then Guard.after('give', src, piece) end
  return uid, why, uid and { key = p.key, tex = p.tex or 0, label = piece.label }
end)

define('take', 2, 'change', function(src, uid)
  if not here(src) then return false, 'player' end
  if type(uid) ~= 'string' then return false, 'piece' end
  local ok, piece, why = Guard.lock(src, function() return Worn.remove(src, uid) end)
  if not ok then return false, piece end
  if not piece then return false, why end
  Worn.push(src)
  local def = Pieces.SLOT[piece.slot]
  return copy(piece), nil, { key = def and Pieces.pieceKey(piece.g, Pieces.partOf(def), piece.coll, piece.li), tex = piece.tex, label = piece.label }
end)

local function setPrices(keys, price) return Prices.set(keys, price) end

define('setPrice', 2, 'change', function(ref, price)
  if type(ref) == 'table' and ref.category then
    if (ref.g ~= 'm' and ref.g ~= 'f') or not Pieces.CAT[ref.category] then return false, 'piece' end
    return setPrices({ ('cat|%s|%s'):format(ref.g, ref.category) }, price)
  end
  local p = Pieces.ref(ref)
  if not p then return false, 'piece' end
  local key = Pieces.priceKey(p.g, p.cat, p.coll, p.li)
  return setPrices({ p.tex and ('%s|%d'):format(key, p.tex) or key }, price)
end)

define('setPrices', 2, 'change', setPrices)

define('setSale', 3, 'change', function(category, percent, hours)
  if category ~= 'all' and not Pieces.CAT[category] then return false, 'category' end
  if percent == nil or percent == 0 then return Live.drop('sale', category) end
  percent, hours = Pieces.whole(percent, 1, 100), hours ~= nil and Pieces.whole(hours, 1, MAX_HOURS)
  if not percent or hours == nil then return false, 'value' end
  return Live.set('sale', category, { percent = percent, ends = hours and os.time() + hours * 3600 or nil })
end)

local FIELDS = {
  hidden = function(v) if type(v) == 'boolean' then return v end end,
  notForSale = function(v) if type(v) == 'boolean' then return v end end,
  job = function(v)
    if v == false then return false end
    return type(v) == 'string' and v:match('^[%w_]+$') and #v <= 20 and v or nil
  end,
  label = function(v)
    if v == false then return false end
    return text(v, 60)
  end,
  description = function(v)
    if v == false then return false end
    return text(v, 200)
  end,
  weight = function(v)
    if v == false then return false end
    return Pieces.whole(v, 0, 50000)
  end,
  colours = function(v)
    if type(v) ~= 'table' then return nil end
    local out = {}
    for tex, x in pairs(v) do
      local n = Pieces.whole(math.tointeger(tonumber(tex)), 0, 25)
      if not n or type(x) ~= 'table' or type(x.hidden) ~= 'boolean' then return nil end
      out[tostring(n)] = { hidden = x.hidden }
    end
    return out
  end,
}

local function cleanChanges(changes)
  if type(changes) ~= 'table' or next(changes) == nil then return nil end
  local out = {}
  for field, v in pairs(changes) do
    if FIELDS[field] then out[field] = FIELDS[field](v) end
    if out[field] == nil then return nil end
  end
  return out
end

local function changedRow(key, good)
  local row = copy(Live.get('piece', key)) or {}
  for field, v in pairs(good) do
    if field == 'colours' then
      row.colours = row.colours or {}
      for tex, x in pairs(v) do row.colours[tex] = x end
    else
      row[field] = v
    end
  end
  return row
end

local function readMany(list)
  if type(list) ~= 'table' or #list == 0 or #list > MAX_PIECES then return nil end
  local out = {}
  for _, ref in ipairs(list) do
    local p = Pieces.ref(ref)
    if not p then return nil end
    out[p.key] = p
  end
  return out
end

define('setPiece', 2, 'change', function(ref, changes)
  local p = Pieces.ref(ref)
  if not p then return false, 'piece' end
  local good = cleanChanges(changes)
  if not good then return false, 'value' end
  return Live.set('piece', p.key, changedRow(p.key, good))
end)

define('setPieces', 2, 'change', function(list, changes)
  local pieces = readMany(list)
  if not pieces then return false, 'piece' end
  local good = cleanChanges(changes)
  if not good then return false, 'value' end
  local rows = {}
  for key in pairs(pieces) do rows[key] = changedRow(key, good) end
  return Live.setMany('piece', rows)
end)

define('resetPieces', 1, 'change', function(list)
  local pieces = readMany(list)
  if not pieces then return false, 'piece' end
  local rows = {}
  for key in pairs(pieces) do rows[key] = false end
  return Live.setMany('piece', rows)
end)

define('resetPiece', 1, 'change', function(ref)
  local p = Pieces.ref(ref)
  if not p then return false, 'piece' end
  return Live.drop('piece', p.key)
end)

local function number(v, low, high) return type(v) == 'number' and v >= low and v <= high and v + 0.0 or nil end

local function cleanPlace(d)
  if type(d) ~= 'table' then return nil end
  local c = d.coords
  local kind = type(c)
  if kind ~= 'table' and kind ~= 'vector3' and kind ~= 'vector4' then return nil end
  local x, y, z = number(c.x, -MAX_COORD, MAX_COORD), number(c.y, -MAX_COORD, MAX_COORD), number(c.z, -MAX_COORD, MAX_COORD)
  local radius = number(d.radius or 3.0, 1.0, 10.0)
  local label = d.label ~= nil and text(d.label, 40)
  if not x or not y or not z or not radius or label == nil then return nil end
  return { coords = { x = x, y = y, z = z }, radius = radius, label = label or nil }
end

local function cleanStore(d)
  local out = cleanPlace(d)
  if not out or d.blip == nil then return out end
  out.blip = d.blip ~= false and Pieces.blip(d.blip)
  if out.blip == nil then return nil end
  return out
end

local function cleanRoom(d)
  local out = cleanPlace(d)
  local grade = out and Pieces.whole(d.minGrade or 0, 0, 1000)
  if not grade or type(d.job) ~= 'string' or #d.job > 40 or not d.job:match('^[%w_%-]+$') then return nil end
  out.job, out.minGrade, out.onDutyOnly = d.job, grade, d.onDutyOnly == true
  if d.blip ~= nil and d.blip ~= false then
    out.blip = Pieces.blip(d.blip)
    if not out.blip then return nil end
  end
  return out
end

local function has(list, id)
  for _, p in ipairs(list) do
    if p.id == id then return true end
  end
  return false
end

local function definePlace(kind, name, clean, list)
  define('set' .. name, 2, 'change', function(id, d)
    local row = clean(d)
    if not row then return false, 'value' end
    if id == nil then
      id = ('%s:%s'):format(kind, Pieces.newUid())
    elseif type(id) ~= 'string' or id:sub(1, 7) == 'script:' or not has(list(), id) then
      return false, 'id'
    end
    if not Live.set(kind, id, row) then return false, 'failed' end
    return id
  end)

  define('remove' .. name, 1, 'change', function(id)
    if type(id) ~= 'string' or id:sub(1, 7) == 'script:' or not has(list(), id) then return false, 'id' end
    if id:sub(1, 7) == 'config:' then return Live.set(kind, id, { removed = true }) end
    return Live.drop(kind, id)
  end)

  define('reset' .. name, 1, 'change', function(id)
    if type(id) ~= 'string' or id:sub(1, 7) ~= 'config:' or not Live.get(kind, id) then return false, 'id' end
    return Live.drop(kind, id)
  end)

  define('register' .. name, 2, 'act', function(id, d)
    local row = clean(d)
    local key = type(id) == 'string' and id:match('^[%w_%-]+$')
    if not row or not key or #key > 40 then return false, 'value' end
    return Live.lend(kind, GetInvokingResource() or RES, key, row)
  end)

  define('unregister' .. name, 1, 'act', function(id)
    if type(id) ~= 'string' or not id:match('^[%w_%-]+$') then return false, 'id' end
    Live.lend(kind, GetInvokingResource() or RES, id, nil)
    return true
  end)
end

define('registerKnown', 2, 'act', function(viewer, target) return Names.set(GetInvokingResource() or RES, viewer, target, true) end)

define('unregisterKnown', 2, 'act', function(viewer, target) return Names.set(GetInvokingResource() or RES, viewer, target, false) end)

local function cleanShop(kind)
  return function(d)
    local out = cleanStore(d)
    if not out or d.prices == nil then return out end
    if type(d.prices) ~= 'table' then return nil end
    local known = {}
    for _, key in ipairs(Look.priceKeys(kind)) do known[key] = true end
    out.prices = {}
    for key, v in pairs(d.prices) do
      out.prices[key] = known[key] and Pieces.whole(v, 0, MAX_PRICE) or nil
      if out.prices[key] == nil then return nil end
    end
    return out
  end
end

definePlace('store', 'Store', cleanStore, Live.stores)
definePlace('room', 'Room', cleanRoom, Live.rooms)
for _, kind in ipairs({ 'barber', 'surgeon', 'tattoo' }) do
  local name = kind:sub(1, 1):upper() .. kind:sub(2)
  local function list(all) return Live.shops(kind, all) end
  define('get' .. name .. 's', 1, 'read', list)
  definePlace(kind, name, cleanShop(kind), list)
end

define('getShopServices', 0, 'read', function()
  local out = {}
  for kind in pairs(Look.SHOPS) do
    out[kind] = { services = {}, blip = Config.Shops[kind].blip }
    for i, key in ipairs(Look.priceKeys(kind)) do out[kind].services[i] = { key = key, price = Config.Shops[kind].prices[key] or 0 } end
  end
  return out
end)

define('setSetting', 2, 'change', function(name, value)
  local s = type(name) == 'string' and Live.setting(name)
  if not s or not s.ok(value) then return false, 'value' end
  return Live.set('setting', name, { value = value })
end)

define('resetSetting', 1, 'change', function(name)
  if type(name) ~= 'string' or not Live.setting(name) then return false, 'value' end
  return Live.drop('setting', name)
end)

local function open(src, what) TriggerClientEvent(RES .. ':open', src, what) end

local function minutesOf(v) return Pieces.whole(v == nil and 15 or v, 1, MAX_MINUTES) end

define('openStore', 2, 'act', function(src, minutes)
  minutes = minutesOf(minutes)
  if not here(src) or not minutes then return false, 'player' end
  Store.allow(src, minutes)
  open(src, 'store')
  return true
end)

define('openRoom', 2, 'act', function(src, minutes)
  minutes = minutesOf(minutes)
  if not here(src) or not minutes then return false, 'player' end
  Rooms.allow(src, minutes)
  open(src, 'room')
  return true
end)

define('openScreen', 1, 'act', function(src)
  if not here(src) then return false, 'player' end
  open(src, 'screen')
  return true
end)

local function openInventory(src)
  if not here(src) then return false, 'player' end
  if not Bridge.inventory.open then return false, 'unsupported' end
  Bridge.inventory.open(src)
  return true
end

define('openInventory', 1, 'act', openInventory)

Bridge.onReady(function()
  Bridge.ui.register('admin', { rate = 100, dead = true, always = true }, function(src, name, ...)
    local def = type(name) == 'string' and calls[name]
    if not def or name:match('^u?n?register') or not Bridge.framework.isAdmin(src) then return false, 'not_allowed' end
    local list = table.pack(...)
    local more = list[def.args + 1]
    return Api.call(name, { by = src, char = type(more) == 'table' and more.char or nil }, table.unpack(list, 1, def.args))
  end)

  Bridge.ui.register('ask', { rate = 500 }, function(src, what)
    if what == 'store' then return Store.mayOpen(src) end
    if what == 'inventory' then return openInventory(src) end
    return false
  end)
end)
