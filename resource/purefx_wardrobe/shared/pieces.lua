local RES = GetCurrentResourceName()
local SHIRT = { auto = true, tee = true, bu = true, crop = true, none = true }

Pieces = {}

local CAT, SLOT_KEY = {}, {}
for i, c in ipairs(Config.Categories) do
  CAT[c.key] = c
  c.order = i
  c.label = c.label or L('cat_' .. c.key)
end
for i, s in ipairs(Config.WornSlots) do
  s.index = i
  s.label = s.label or L('slot_' .. s.key)
  for _, c in ipairs(s.cats) do SLOT_KEY[c] = s.key end
end

Pieces.CAT = CAT
Pieces.CLASH = { gloves = 'decal', decal = 'gloves' }

local SLOT = {}
for _, s in ipairs(Config.WornSlots) do SLOT[s.key] = s end
Pieces.SLOT = SLOT

function Pieces.slotOf(cat) return SLOT_KEY[cat] end

local function key(coll, li) return ('%s:%d'):format(coll:lower(), li) end
Pieces.key = key

function Pieces.partOf(cat) return cat.prop and ('p' .. cat.prop) or tostring(cat.comp) end

function Pieces.slotAt(g, part, coll, li)
  for _, s in ipairs(Config.WornSlots) do
    if Pieces.partOf(s) == part and (s.comp ~= 10 or (CAT[s.cats[1]].gloves == true) == (Pieces.gloves(g).set[key(coll, li)] == true)) then return s.key end
  end
end

local function read(file)
  local raw = LoadResourceFile(RES, 'data/' .. file)
  if not raw then
    if IsDuplicityVersion() then print(('[%s] data/%s is not there, going on without it'):format(RES, file)) end
    return {}
  end
  local ok, d = pcall(json.decode, raw)
  if ok and type(d) == 'table' then return d end
  print(('^1[%s] data/%s could not be read^0'):format(RES, file))
  return {}
end

local cache = {}
local function once(name, build)
  if cache[name] == nil then cache[name] = build() end
  return cache[name]
end

local CHOICES = {
  inventory = { 'belt', 'rail', 'stack', 'wings', 'mat', 'screen' },
  clothing = { 'mirror', 'tags' },
  store = { 'catalogue', 'look', 'boutique', 'body', 'mirror', 'boards', 'prices' },
  admin = { 'window', 'sides' },
}

function Pieces.option(name)
  if not CHOICES[name] then return nil end
  local picked = once('options', function() return read('options.json') end)[name]
  for _, v in ipairs(CHOICES[name]) do
    if v == picked then return v end
  end
  return CHOICES[name][1]
end

local function splitKey(k)
  local g, coll, part, li = k:match('^([mf]):([%w_]*):(p?%d+):(%d+)$')
  if not g then return nil end
  return g, coll == 'base' and '' or coll:lower(), part, math.tointeger(tonumber(li))
end
Pieces.splitKey = splitKey

function Pieces.pieceKey(g, part, coll, li) return ('%s:%s:%s:%d'):format(g, coll == '' and 'base' or coll:lower(), part, li) end

local live = {}

local function merged(e, x)
  local out = {}
  for k, v in pairs(e or {}) do out[k] = v end
  if x.hidden ~= nil then out.hidden, out.shown = x.hidden or nil, not x.hidden or nil end
  if x.notForSale ~= nil then out.notForSale = x.notForSale or nil end
  if x.job ~= nil then out.job = x.job or nil end
  if x.label ~= nil or x.description ~= nil or x.weight ~= nil then
    local item = {}
    for k, v in pairs(type(out.item) == 'table' and out.item or {}) do item[k] = v end
    if x.label ~= nil then out.label, item.label = x.label or nil, x.label or nil end
    if x.description ~= nil then item.description = x.description or nil end
    if x.weight ~= nil then item.weight = x.weight or nil end
    out.item = item
  end
  if x.colours then
    local colours = {}
    for tex, c in pairs(out.colours or {}) do colours[tex] = c end
    for tex, c in pairs(x.colours) do
      local to = {}
      for k, v in pairs(colours[tex] or {}) do to[k] = v end
      to.hidden, to.shown = c.hidden or nil, not c.hidden or nil
      colours[tex] = to
    end
    out.colours = colours
  end
  return out
end

function Pieces.setLive(map)
  live = map
  for name in pairs(cache) do
    if name == 'script' or name:find('^listed_') or name:find('^prices_') then cache[name] = nil end
  end
end

function Pieces.liveNames(g)
  local out = {}
  for k, x in pairs(live) do
    if x.label and k:sub(1, 1) == g then out[k] = x.label end
  end
  return out
end

function Pieces.ref(ref)
  if type(ref) ~= 'table' then return nil end
  local g, coll, li, cat = ref.g, ref.coll, ref.li, ref.cat
  if type(ref.key) == 'string' then
    local part
    g, coll, part, li = splitKey(ref.key)
    local slot = g and Pieces.slotAt(g, part, coll, li)
    cat = slot and SLOT[slot].cats[1]
  end
  local def = cat and CAT[cat]
  li = Pieces.whole(li, 0, 4095)
  coll = Pieces.coll(coll)
  if (g ~= 'm' and g ~= 'f') or not def or not li or not coll then return nil end
  return { g = g, cat = cat, coll = coll, li = li, tex = Pieces.whole(ref.tex, 0, 25), shirt = SHIRT[ref.shirt] and ref.shirt or nil, shirtTex = ref.shirtTex,
    part = Pieces.partOf(def), key = Pieces.pieceKey(g, Pieces.partOf(def), coll, li) }
end

local function scripted(g)
  return once('script', function()
    local out = { m = {}, f = {} }
    for k, v in pairs(read('script_data.json').pieces or {}) do
      local pg, coll, part, li = splitKey(k)
      if pg and type(v) == 'table' then
        out[pg][part] = out[pg][part] or {}
        out[pg][part][key(coll, li)] = v
      end
    end
    for k, x in pairs(live) do
      local pg, coll, part, li = splitKey(k)
      if pg then
        out[pg][part] = out[pg][part] or {}
        out[pg][part][key(coll, li)] = merged(out[pg][part][key(coll, li)], x)
      end
    end
    return out
  end)[g]
end

local function entry(g, part, coll, li)
  local list = scripted(g)[part]
  return list and list[key(coll, li)]
end

function Pieces.match(g)
  return once('match_' .. g, function()
    local d = read(('match_%s.json'):format(g))
    local function sets(lists)
      local out = {}
      for part, list in pairs(lists or {}) do
        local set = {}
        for _, k in ipairs(list) do set[tostring(k):lower()] = true end
        out[tostring(part)] = set
      end
      return out
    end
    return { tops = d.tops or {}, hide = sets(d.hide), waiting = sets(d.waiting) }
  end)
end

function Pieces.hidden(g, part, coll, li, tex)
  local m = Pieces.match(g)
  local waiting = m.waiting[part]
  if waiting and waiting[key(coll, li)] then return true end
  local e = entry(g, part, coll, li)
  local set = m.hide[part]
  if set and set[key(coll, li)] and not (e and e.shown) then return true end
  if not e then return false end
  if e.hidden or e.removed then return true end
  local c = tex and e.colours and e.colours[tostring(tex)]
  return c ~= nil and (c.hidden or c.removed) == true
end

local function placeholders(g, part)
  local all = once('placeholders', function()
    local ok, d = pcall(json.decode, LoadResourceFile(RES, 'lists/placeholders.json') or '{}')
    return ok and type(d) == 'table' and d or {}
  end)
  return all[g] and all[g][part] or {}
end

function Pieces.placeholder(g, part, coll, li, tex)
  local list = placeholders(g, part)[key(coll, li)]
  if not list then return false end
  local e = entry(g, part, coll, li)
  local c = e and e.colours and e.colours[tostring(tex)]
  if c and c.shown then return false end
  if list == true then return not (e and e.shown) end
  for _, t in ipairs(list) do
    if t == tex then return true end
  end
  return false
end

function Pieces.firstColour(g, part, coll, li, count)
  if not placeholders(g, part)[key(coll, li)] then return 0 end
  for tex = 0, count - 1 do
    if not Pieces.placeholder(g, part, coll, li, tex) and not Pieces.hidden(g, part, coll, li, tex) then return tex end
  end
  return 0
end

function Pieces.listed(g, part)
  return once(('listed_%s_%s'):format(g, part), function()
    local out = { hide = {}, jobs = {}, off = {} }
    for k in pairs(Pieces.match(g).hide[part] or {}) do out.hide[k] = true end
    for k, tex in pairs(placeholders(g, part)) do
      if tex == true then out.hide[k] = true end
    end
    for k, e in pairs(scripted(g)[part] or {}) do
      if e.hidden or e.removed then out.hide[k] = true elseif e.shown then out.hide[k] = nil end
      if e.job then out.jobs[k] = true end
      if e.notForSale then out.off[k] = true end
    end
    for k in pairs(Pieces.match(g).waiting[part] or {}) do out.hide[k] = true end
    return out
  end)
end

function Pieces.forSale(piece)
  local e = entry(piece.g, Pieces.partOf(SLOT[piece.slot]), piece.coll, piece.li)
  return not (e and e.notForSale)
end

function Pieces.jobGroup(g, part, coll, li)
  local e = entry(g, part, coll, li)
  return e and e.job or nil
end

function Pieces.jobPieces(g, groups)
  local out = {}
  for part, list in pairs(scripted(g)) do
    for k, e in pairs(list) do
      if e.job and groups[e.job] and not e.hidden and not e.removed then
        out[part] = out[part] or {}
        out[part][k] = true
      end
    end
  end
  return out
end

function Pieces.groupsOf(job)
  local out = {}
  for group, jobs in pairs(Config.JobGroups) do
    for _, j in ipairs(jobs) do if j == job then out[group] = true end end
  end
  return out
end

function Pieces.topChoice(g, coll, li)
  local e = entry(g, '11', coll, li)
  local out = {}
  if not e then return out end
  if type(e.arm) == 'string' then
    local ag, acoll, part, ali = splitKey(e.arm)
    if ag == g and part == '3' then out.arm = { acoll, ali } end
  end
  if SHIRT[e.shirt] and e.shirt ~= 'auto' then out.shirt = e.shirt end
  return out
end

function Pieces.gloves(g)
  return once('gloves_' .. g, function()
    local out = { list = read(('gloves_%s.json'):format(g)), set = {}, keeps = {} }
    for _, x in ipairs(out.list) do
      local k = key(x.c, x.l)
      out.set[k] = true
      if x.k == 1 then out.keeps[k] = true end
    end
    return out
  end)
end

function Pieces.gear(g)
  return once('gear_' .. g, function()
    local out = { list = read(('gear_%s.json'):format(g)), set = {} }
    for _, x in ipairs(out.list) do out.set[key(x.c, x.l)] = x.job and 'job' or true end
    return out
  end)
end

function Pieces.handless(g)
  return once('handless_' .. g, function()
    local to, from = read(('handless_%s.json'):format(g)), {}
    for k, v in pairs(to) do
      local coll, li = k:match('^(.*):(%d+)$')
      if coll then from[key(v[1], math.tointeger(v[2]))] = { coll, math.tointeger(tonumber(li)) } end
    end
    return { to = to, from = from }
  end)
end

local function fitted(g)
  return once('fitted_' .. g, function()
    local out = { ['3'] = {}, ['8'] = {} }
    local function add(part, v)
      if v then out[part][key(v[1], v[2])] = true end
    end
    for _, e in pairs(Pieces.match(g).tops) do
      for _, field in ipairs({ 'a', 'ta', 'ba', 'ca' }) do add('3', e[field]) end
      for _, shirt in pairs(e.s or {}) do add('8', shirt) end
    end
    for arm, copy in pairs(Pieces.handless(g).to) do
      out['3'][arm] = true
      add('3', copy)
    end
    for top in pairs(scripted(g)['11'] or {}) do
      local coll, li = top:match('^(.*):(%d+)$')
      add('3', Pieces.topChoice(g, coll, math.tointeger(tonumber(li))).arm)
    end
    return out
  end)
end

function Pieces.emptied(g, part, coll, li)
  local kind = coll:lower():match('^purefx_(%a+)_')
  return (kind == 'arms' or kind == 'shirts') and next(Pieces.match(g).tops) ~= nil and not fitted(g)[part][key(coll, li)]
end

function Pieces.packLabel(coll)
  if coll == nil or coll == '' then return L('ui_rockstar') end
  for _, p in ipairs(Config.PackLabels) do
    local found = coll:match(p[1])
    if found then return (p[2]:gsub('%%s', found)) end
  end
  return coll
end

function Pieces.image(g, coll, prefix, li)
  local folder = coll == '' and 'base' or coll:lower()
  return ('nui://%s/html/pics/%s/%s/%s_%03d_a.webp'):format(RES, g, folder, prefix, li)
end

function Pieces.describe(piece)
  return L('piece_desc', Pieces.packLabel(piece.coll), piece.li, piece.tex + 1)
end

function Pieces.relocate(piece, part, coll, li)
  local old = SLOT[piece.slot]
  local slot = part == Pieces.partOf(old) and piece.slot or Pieces.slotAt(piece.g, part, coll, li)
  if not slot then return false end
  local cat = CAT[SLOT[slot].cats[1]]
  local describes = piece.description ~= nil and piece.tex ~= nil and piece.description == Pieces.describe(piece)
  if piece.label == CAT[old.cats[1]].label then piece.label = cat.label end
  piece.slot, piece.coll, piece.li = slot, coll, li
  if piece.image then piece.image = Pieces.image(piece.g, coll, cat.prefix, li) end
  if describes then piece.description = Pieces.describe(piece) end
  if slot ~= old.key then
    local top = slot == 'top'
    piece.shirt, piece.shirtTex = top and 'auto' or nil, top and 0 or nil
  end
  return true
end

local function whole(v, low, high)
  if type(v) ~= 'number' then return nil end
  v = math.tointeger(v)
  return v and v >= low and v <= high and v or nil
end
Pieces.whole = whole

function Pieces.validColl(coll)
  return type(coll) == 'string' and #coll <= 64 and coll:match('^[%w_]*$') ~= nil
end

function Pieces.coll(coll)
  if not Pieces.validColl(coll) then return nil end
  return coll:lower() == 'base' and '' or coll
end

function Pieces.sound(p)
  return type(p) == 'table' and SLOT[p.slot] ~= nil and (p.g == 'm' or p.g == 'f') and Pieces.validColl(p.coll) and whole(p.li, 0, 4095) ~= nil and whole(p.tex, 0, 25) ~= nil
end

function Pieces.aliases(g)
  return once('aliases_' .. g, function()
    local out = {}
    for _, x in ipairs(read(('items_%s.json'):format(g)).pieces or {}) do
      if type(x) == 'table' and type(x.key) == 'string' and type(x.aliasKey) == 'string' then
        local fromG, fromColl, fromPart, fromLi = splitKey(x.key)
        local toG, coll, part, li = splitKey(x.aliasKey)
        if fromG == g and toG == g then
          out[fromPart] = out[fromPart] or {}
          out[fromPart][key(fromColl, fromLi)] = { part = part, coll = coll, li = li }
        end
      end
    end
    return out
  end)
end

function Pieces.now(piece)
  local def = SLOT[piece.slot]
  if not def or (piece.g ~= 'm' and piece.g ~= 'f') or not Pieces.validColl(piece.coll) or not whole(piece.li, 0, 4095) then return piece end
  local list = Pieces.aliases(piece.g)[Pieces.partOf(def)]
  local to = list and list[key(piece.coll, piece.li)]
  if not to then return piece end
  local out = {}
  for k, v in pairs(piece) do out[k] = v end
  return Pieces.relocate(out, to.part, to.coll, to.li) and out or piece
end

function Pieces.clean(g, b, groups)
  if type(b) ~= 'table' then return nil end
  local cat = CAT[b.cat]
  local slot = cat and SLOT_KEY[b.cat]
  local li, tex, coll = whole(b.li, 0, 4095), whole(b.tex, 0, 25), Pieces.coll(b.coll)
  if not slot or not li or not tex or not coll then return nil end
  local part = Pieces.partOf(cat)
  if Pieces.hidden(g, part, coll, li, tex) then return nil end
  local job = Pieces.jobGroup(g, part, coll, li)
  if job and not (groups and groups[job]) then return nil end
  if cat.comp == 10 and (cat.gloves == true) ~= (Pieces.gloves(g).set[key(coll, li)] == true) then return nil end

  local e = entry(g, part, coll, li) or {}
  local item = type(e.item) == 'table' and e.item or {}
  local defaults = once('items', function() return read('items.json') end)
  local piece = { g = g, slot = slot, coll = coll, li = li, tex = tex }
  piece.label = item.label or e.label or defaults.label or cat.label
  piece.description = item.description or defaults.description or Pieces.describe(piece)
  piece.weight = item.weight or defaults.weight or Config.ItemWeight
  if Config.ItemPictures then piece.image = Pieces.image(g, coll, cat.prefix, li) end
  if b.cat == 'tops' then
    piece.shirt = SHIRT[b.shirt] and b.shirt or 'auto'
    piece.shirtTex = b.shirtTex == 1 and 1 or 0
  end
  return piece
end

function Pieces.about(g, cat, coll, li, tex)
  local def = CAT[cat]
  local part = Pieces.partOf(def)
  local e = entry(g, part, coll, li) or {}
  local item = type(e.item) == 'table' and e.item or {}
  return { g = g, cat = cat, slot = SLOT_KEY[cat], coll = coll, li = li, tex = tex, label = item.label or e.label or def.label, pack = Pieces.packLabel(coll),
    picture = Pieces.image(g, coll, def.prefix, li), job = e.job, hidden = Pieces.hidden(g, part, coll, li, tex), notForSale = e.notForSale == true, removed = e.removed == true,
    colours = e.colours or {} }
end

function Pieces.priceKey(g, cat, coll, li) return ('%s|%s|%s|%d'):format(g, coll:lower(), CAT[cat].prefix, li) end

function Pieces.listPrice(g, cat, coll, li, tex)
  local e = entry(g, Pieces.partOf(CAT[cat]), coll, li)
  if not e then return nil end
  local c = e.colours and e.colours[tostring(tex)]
  return c and c.price or e.price
end

function Pieces.listPrices(g)
  return once('prices_' .. g, function()
    local out = {}
    for part, list in pairs(scripted(g)) do
      for _, c in ipairs(Config.Categories) do
        if Pieces.partOf(c) == part then
          for k, e in pairs(list) do
            local coll, li = k:match('^(.*):(%d+)$')
            local pk = Pieces.priceKey(g, c.key, coll, math.tointeger(tonumber(li)))
            out[pk] = e.price
            for tex, x in pairs(e.colours or {}) do out[pk .. '|' .. tex] = x.price end
          end
        end
      end
    end
    return out
  end)
end

function Pieces.priceOf(g, cat, coll, li, tex, saved)
  local k = Pieces.priceKey(g, cat, coll, li)
  return saved[k .. '|' .. tex] or saved[k] or Pieces.listPrice(g, cat, coll, li, tex) or saved[('cat|%s|%s'):format(g, cat)] or Config.DefaultPrice
end

local PRICE_KEYS = { '^[mf]|[%w_]*|[%w_]+|%d+$', '^[mf]|[%w_]*|[%w_]+|%d+|%d+$', '^cat|[mf]|[%w_]+$' }
function Pieces.validPriceKey(k)
  if type(k) ~= 'string' or #k > 120 then return false end
  for _, p in ipairs(PRICE_KEYS) do if k:match(p) then return true end end
  return false
end

local counter = 0
function Pieces.newUid()
  counter = (counter + 1) % 65536
  return ('%08x%04x%04x'):format(os.time() & 0xffffffff, math.random(0, 65535), counter)
end
