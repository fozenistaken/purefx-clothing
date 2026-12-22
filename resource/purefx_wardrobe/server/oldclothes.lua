local RES = GetCurrentResourceName()
local MODEL = { mp_m_freemode_01 = 'm', mp_f_freemode_01 = 'f', [tostring(`mp_m_freemode_01`)] = 'm', [tostring(`mp_f_freemode_01`)] = 'f' }
local GENDER = { male = 'm', female = 'f' }
local KIND = { qbox = 'skins', qbcore = 'skins', ox_core = 'skins', esx = 'esx' }
local UNIFORM_PARTS = { '1', '3', '4', '5', '6', '7', '8', '9', '10', '11', 'p0', 'p1', 'p2', 'p6', 'p7' }
local MAX_RUNS, MAX_TOTAL, ASK_MS = 4000, 60000, 120000

local PARTS = {}
for c = 0, 11 do PARTS[#PARTS + 1] = tostring(c) end
for _, a in ipairs({ 0, 1, 2, 6, 7 }) do PARTS[#PARTS + 1] = 'p' .. a end

OldClothes = {}

local asked = {}

local function decode(s)
  if type(s) == 'table' then return s end
  local ok, v = pcall(json.decode, s or '')
  return ok and type(v) == 'table' and v or nil
end

local function tell(src, kind, key, ...)
  if src > 0 then Bridge.ui.notify(src, kind, key, ...) else print(L(key, ...)) end
end

function OldClothes.read(raw)
  if type(raw) ~= 'table' then return nil end
  local out, total = {}, 0
  for _, g in ipairs({ 'm', 'f' }) do
    if type(raw[g]) ~= 'table' then return nil end
    out[g] = {}
    for _, part in ipairs(PARTS) do
      local runs, list, at = raw[g][part], {}, 0
      if type(runs) ~= 'table' or #runs > MAX_RUNS then return nil end
      for i, r in ipairs(runs) do
        if type(r) ~= 'table' then return nil end
        local coll, li, n = Pieces.coll(r[1]), Pieces.whole(r[2], 0, 4095), Pieces.whole(r[3], 1, 4096)
        if not coll or not li or not n then return nil end
        list[i] = { at, coll, li, n }
        at, total = at + n, total + n
        if total > MAX_TOTAL then return nil end
      end
      out[g][part] = list
    end
  end
  return out
end

local function find(map, g, part, global)
  for _, r in ipairs(map[g][part] or {}) do
    if global >= r[1] and global < r[1] + r[4] then return r[2], r[3] + global - r[1] end
  end
end

local function entries(o)
  local out = {}
  for _, e in ipairs(type(o.components) == 'table' and o.components or {}) do
    if type(e) == 'table' and Pieces.whole(e.component_id, 0, 11) then out[tostring(math.tointeger(e.component_id))] = e end
  end
  for _, e in ipairs(type(o.props) == 'table' and o.props or {}) do
    if type(e) == 'table' and Pieces.whole(e.prop_id, 0, 12) then out['p' .. math.tointeger(e.prop_id)] = e end
  end
  return out
end

local function worn(g, def, e)
  local d = e and Pieces.whole(e.drawable, -1, 65535)
  if not d or d < 0 or (not def.prop and d == (Config.Off[g] or {})[def.comp]) then return nil end
  return d, Pieces.whole(e.texture, 0, 25) or 0
end

local function each(map, g, o, fn)
  local got, done = entries(o), {}
  for _, def in ipairs(Config.WornSlots) do
    local part = Pieces.partOf(def)
    local e = got[part]
    if e and not done[part] then
      local d, tex = worn(g, def, e)
      local coll, li
      if d then coll, li = find(map, g, part, d) end
      local piece, kind
      if coll then
        for _, cat in ipairs(def.cats) do
          if not piece then piece, kind = Pieces.clean(g, { cat = cat, coll = coll, li = li, tex = tex }), cat end
        end
      end
      if piece or not coll then
        done[part] = true
        fn(def, e, piece and { cat = kind, slot = piece.slot, coll = piece.coll, li = piece.li, tex = piece.tex }, coll, li)
      end
    end
  end
  for _, def in ipairs(Config.WornSlots) do
    local part = Pieces.partOf(def)
    if got[part] and not done[part] then
      done[part] = true
      local d = worn(g, def, got[part])
      local coll, li
      if d then coll, li = find(map, g, part, d) end
      fn(def, got[part], nil, coll, li)
    end
  end
end

local function piecesOf(map, g, o)
  local out = {}
  each(map, g, o, function(_, _, piece)
    if piece then out[#out + 1] = piece end
  end)
  return out
end

local function marked(o)
  for _, list in ipairs({ o.components, o.props }) do
    for _, e in ipairs(type(list) == 'table' and list or {}) do
      if type(e) == 'table' and e.slot then return true end
    end
  end
  return false
end

local function mark(map, g, o)
  each(map, g, o, function(def, e, _, coll, li)
    e.slot = def.key
    if coll then e.collection, e['local'] = coll, li end
  end)
end

local function lookOf(map, g, o)
  local got, look, any = entries(o), {}, false
  for _, part in ipairs(UNIFORM_PARTS) do
    local e = got[part]
    local d = e and Pieces.whole(e.drawable, -1, 65535)
    if d and d < 0 and part:sub(1, 1) == 'p' then
      look[part] = { '', -1, 0 }
    elseif d and d >= 0 then
      local coll, li = find(map, g, part, d)
      if coll then
        look[part], any = { coll, li, Pieces.whole(e.texture, 0, 25) or 0 }, true
      end
    end
  end
  return any and look or nil
end

local function keyOf(p) return table.concat({ p.slot, p.coll:lower(), p.li, p.tex }, '|') end

function OldClothes.run(map)
  local c = { chars = 0, worn = 0, extra = 0, outfits = 0, uniforms = 0, gangs = 0, unread = 0, backup = '' }
  local chars = {}
  for _, r in ipairs(DB.oldLooks(KIND[Bridge.names.framework])) do
    local skin = decode(r.skin)
    local g = skin and (MODEL[tostring(r.model)] or MODEL[tostring(skin.model)])
    if g and Convert.kind(skin, r.model) == 'illenium' then
      chars[tostring(r.citizenid)] = { g = g, worn = piecesOf(map, g, skin), pieces = {} }
    else
      c.unread = c.unread + 1
    end
  end
  local rewrite = {}
  for _, o in ipairs(DB.oldOutfits()) do
    local g, data = MODEL[tostring(o.model)], { components = decode(o.components) or {}, props = decode(o.props) or {} }
    if g and not marked(data) then
      local cid = tostring(o.citizenid)
      local ch = chars[cid]
      if not ch then
        ch = { g = g, worn = {}, pieces = {} }
        chars[cid] = ch
      end
      if ch.g == g then
        for _, p in ipairs(piecesOf(map, g, data)) do ch.pieces[#ch.pieces + 1] = p end
      end
      mark(map, g, data)
      rewrite[#rewrite + 1] = { id = o.id, components = data.components, props = data.props }
    end
  end
  local rows = {}
  for cid, ch in pairs(chars) do
    local seen, pieces = {}, {}
    for _, p in ipairs(ch.worn) do seen[keyOf(p)] = true end
    for _, p in ipairs(ch.pieces) do
      local k = keyOf(p)
      if not seen[k] then
        seen[k] = true
        pieces[#pieces + 1] = p
      end
    end
    if #ch.worn + #pieces > 0 then
      rows[#rows + 1] = { charId = cid, g = ch.g, worn = ch.worn, pieces = pieces }
      c.worn, c.extra = c.worn + #ch.worn, c.extra + #pieces
    end
  end
  table.sort(rows, function(a, b) return a.charId < b.charId end)
  c.chars = DB.grantsAdd(rows)
  c.backup = DB.oldOutfitsPut(rewrite)
  if not c.backup then return nil end
  c.outfits = #rewrite
  local have = {}
  for _, m in ipairs(DB.oldBosses()) do
    if tostring(m.type):lower() ~= 'job' then
      c.gangs = c.gangs + 1
    else
      local g = GENDER[tostring(m.gender):lower()] or MODEL[tostring(m.model)]
      local name, job = Rooms.cleanName(m.name), type(m.job_name) == 'string' and m.job_name or nil
      local look = g and lookOf(map, g, { components = decode(m.components) or {}, props = decode(m.props) or {} })
      if look and name and job then
        if not have[job] then
          have[job] = {}
          for _, u in ipairs(DB.uniforms(job)) do have[job][u.name:lower() .. '|' .. u.model] = true end
        end
        local k = name:lower() .. '|' .. g
        if not have[job][k] and DB.uniformAdd(job, name, g, Pieces.whole(m.minrank, 0, 1000) or 0, look) then
          have[job][k] = true
          c.uniforms = c.uniforms + 1
        end
      end
    end
  end
  return c
end

local function pieceOf(g, b)
  local piece = Pieces.clean(g, b)
  if piece then return piece end
  local now = Pieces.now({ g = g, slot = b.slot, coll = b.coll, li = b.li })
  local def = Pieces.SLOT[now.slot]
  return def and Pieces.clean(g, { cat = def.cats[1], coll = now.coll, li = now.li, tex = b.tex })
end

local function give(src, charId)
  local row = DB.grant(charId)
  if not row or not Worn.slots(src) or not Worn.bag(src) or not DB.grantTake(charId) then return end
  local now, later = {}, {}
  for _, b in ipairs(row.worn or {}) do now[#now + 1] = pieceOf(row.g, b) end
  for _, b in ipairs(row.pieces or {}) do later[#later + 1] = pieceOf(row.g, b) end
  local all = {}
  for _, list in ipairs({ now, later }) do
    for _, p in ipairs(list) do all[#all + 1] = Store.mint(p) end
  end
  local saved = Records.save(all)
  for _, p in ipairs(now) do
    if not saved or not Worn.wearNew(src, p, row.g) then Worn.park(charId, p) end
  end
  for _, p in ipairs(later) do
    if not saved or not Worn.give(src, p, false) then Worn.park(charId, p) end
  end
  Worn.push(src)
  if #all > 0 then Bridge.ui.notify(src, 'success', 'clothes_given', #all) end
end

function OldClothes.giveOnline()
  for _, src in ipairs(Bridge.framework.players()) do
    local charId = Bridge.framework.getCharId(src)
    if charId then Guard.lock(src, function() give(src, charId) end) end
  end
end

OldClothes.MODES = {
  clothes = function(src)
    local looks, outfits, bosses = DB.oldLooks(KIND[Bridge.names.framework]), DB.oldOutfits(), DB.oldBosses()
    local open = 0
    for _, o in ipairs(outfits) do
      if not marked({ components = decode(o.components) or {}, props = decode(o.props) or {} }) then open = open + 1 end
    end
    tell(src, 'success', 'clothes_report', #looks, open, #bosses, DB.grantsGiven())
  end,
  clothesrun = function(src)
    if src <= 0 then return tell(src, 'error', 'clothes_ingame') end
    if not KIND[Bridge.names.framework] then return tell(src, 'error', 'import_none') end
    asked[src] = GetGameTimer() + ASK_MS
    TriggerClientEvent(RES .. ':oldNumbers', src)
    tell(src, 'inform', 'clothes_reading')
    return true
  end,
}

Bridge.onReady(function()
  Bridge.ui.register('oldNumbers', { rate = 2000, dead = true }, function(src, raw)
    if (asked[src] or 0) < GetGameTimer() or not Bridge.framework.isAdmin(src) then return false, 'failed' end
    asked[src] = nil
    local map = OldClothes.read(raw)
    if not map then
      tell(src, 'error', 'clothes_bad')
      return false, 'failed'
    end
    local c = OldClothes.run(map)
    if not c then
      tell(src, 'error', 'failed')
      return false, 'failed'
    end
    tell(src, 'success', 'clothes_done', c.chars, c.worn + c.extra, c.worn, c.extra, c.outfits, c.uniforms, c.gangs, c.unread, c.backup)
    Audit.add(Audit.admin(src), 'importclothes', { n = c.chars })
    OldClothes.giveOnline()
    return true
  end)

  Bridge.framework.onLoaded(function(src, charId)
    Guard.lock(src, function() give(src, charId) end)
  end)
end)
