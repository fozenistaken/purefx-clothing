local F = {}

function F.db(e)
  local S = { worn = {}, made = {}, imports = {}, owned = {}, prices = {}, starter = {}, outfits = {}, uniforms = {}, pOutfits = {}, codes = {}, oldLooks = {}, oldOutfits = {}, oldBosses = {}, grants = {}, moves = {}, nextId = 1, fail = {} }
  local function broken(name)
    local f = S.fail[name]
    if f == nil then return false end
    if type(f) == 'number' then
      S.fail[name] = f > 1 and f - 1 or nil
    end
    return true
  end
  local function q(name, fn)
    return function(...)
      local args = table.pack(...)
      return { run = function()
        if broken(name) then return false end
        return fn(table.unpack(args, 1, args.n)) ~= false
      end }
    end
  end
  local function taken(charId, slot)
    for _, r in pairs(S.worn) do if r.char == charId and r.slot == slot then return true end end
    return false
  end
  local DB = { state = S, q = {} }
  DB.q.wornAdd = q('wornAdd', function(uid, charId, slot, piece)
    if S.worn[uid] or (slot and taken(charId, slot)) then return false end
    S.worn[uid] = { uid = uid, char = charId, slot = slot, piece = piece, parked = false }
  end)
  DB.q.wornReal = q('wornReal', function(uid, stamp, charId, slot, piece)
    local r = S.made[uid]
    if not r or r.stamp ~= stamp then return false end
    if S.worn[uid] or (slot and taken(charId, slot)) then return false end
    S.worn[uid] = { uid = uid, char = charId, slot = slot, piece = piece, parked = false }
  end)
  local function keep(p) return { uid = p.uid, stamp = p.stamp, piece = e.json.decode(e.json.encode(p)) } end
  DB.q.madePut = q('madePut', function(uid, stamp, piece)
    S.made[uid] = keep(piece)
    S.made[uid].stamp = stamp
  end)
  DB.q.madeDrop = q('madeDrop', function(uid) S.made[uid] = nil end)
  DB.q.madeAdd = q('madeAdd', function(list)
    for _, p in ipairs(list) do
      if S.made[p.uid] then return false end
      S.made[p.uid] = keep(p)
    end
  end)
  DB.q.madeKeep = q('madeKeep', function(list)
    for _, p in ipairs(list) do S.made[p.uid] = S.made[p.uid] or keep(p) end
  end)
  DB.q.importDone = q('importDone', function(name) S.imports[name] = true end)
  function DB.imported(name) return S.imports[name] == true end
  function DB.made(uid)
    local r = S.made[uid]
    return r and { uid = r.uid, stamp = r.stamp, piece = e.json.decode(e.json.encode(r.piece)) } or nil
  end
  function DB.wearFrom(uid, stamp, charId, slot, piece) return { DB.q.wornFree(uid), DB.q.wornReal(uid, stamp, charId, slot, piece) } end
  DB.q.wornFree = q('wornFree', function(uid)
    if S.worn[uid] and not S.worn[uid].slot then S.worn[uid] = nil end
  end)
  function DB.retake(uid, charId, slot, piece) return { DB.q.wornFree(uid), DB.q.wornAdd(uid, charId, slot, piece) } end
  DB.q.wornAway = q('wornAway', function(uid, charId)
    local r = S.worn[uid]
    if r and r.char == charId then r.slot, r.parked = nil, false end
  end)
  DB.q.wornDrop = q('wornDrop', function(uid) S.worn[uid] = nil end)
  DB.q.wornPark = q('wornPark', function(uid, charId, piece)
    if S.worn[uid] then return false end
    S.worn[uid] = { uid = uid, char = charId, piece = piece, parked = true }
  end)
  function DB.parkIn(uid, charId, piece) return { DB.q.wornFree(uid), DB.q.wornPark(uid, charId, piece) } end
  DB.q.ownedAdd = q('ownedAdd', function(uid, charId, piece) S.owned[uid] = { uid = uid, char = charId, piece = piece } end)
  function DB.ownedTake(uid, charId)
    if not S.owned[uid] or S.owned[uid].char ~= charId then return false end
    S.owned[uid] = nil
    return true
  end
  function DB.run(queries)
    local backup = {}
    for _, part in ipairs({ 'worn', 'owned', 'made', 'imports' }) do
      backup[part] = {}
      for k, v in pairs(S[part]) do
        local copy = v
        if type(v) == 'table' then
          copy = {}
          for a, b in pairs(v) do copy[a] = b end
        end
        backup[part][k] = copy
      end
    end
    for _, x in ipairs(queries) do
      if not x.run() then
        for part, v in pairs(backup) do S[part] = v end
        return false
      end
    end
    return true
  end
  function DB.worn(charId)
    local out = {}
    for _, r in pairs(S.worn) do if r.char == charId then out[#out + 1] = r end end
    table.sort(out, function(a, b) return a.uid < b.uid end)
    return out
  end
  function DB.wornRow(uid) return S.worn[uid] end
  function DB.wornAwayDelete(charId, keep)
    local but = {}
    for _, uid in ipairs(keep) do but[uid] = true end
    for uid, r in pairs(S.worn) do if r.char == charId and not r.slot and not r.parked and not but[uid] then S.worn[uid] = nil end end
  end
  function DB.wornAwayDeleteOne(uid)
    local r = S.worn[uid]
    if r and not r.slot and not r.parked then S.worn[uid] = nil end
  end
  function DB.wornAwayDeleteMany(uids)
    for _, uid in ipairs(uids) do DB.wornAwayDeleteOne(uid) end
  end
  function DB.owned(charId)
    local out = {}
    for _, r in pairs(S.owned) do if r.char == charId then out[#out + 1] = r end end
    table.sort(out, function(a, b) return a.uid < b.uid end)
    return out
  end
  function DB.prices() return S.prices end
  function DB.setPrices(keys, price)
    for _, k in ipairs(keys) do S.prices[k] = price end
    return true
  end
  function DB.starter(charId)
    local r = S.starter[charId]
    return r and { outfit = e.json.decode(e.json.encode(r.outfit)), given = r.given } or nil
  end
  function DB.starterAdd(charId, outfit, given)
    if S.starter[charId] then return false end
    S.starter[charId] = { outfit = outfit, given = given == true }
    return true
  end
  function DB.starterGiven(charId)
    local r = S.starter[charId]
    if r.given then return false end
    r.given = true
    return true
  end
  S.live, S.audit = {}, {}
  local function row(v) return e.json.decode(e.json.encode(v)) end
  function DB.live()
    local out = {}
    for kind, list in pairs(S.live) do
      out[kind] = {}
      for id, v in pairs(list) do out[kind][id] = row(v) end
    end
    return out
  end
  function DB.liveSet(kind, id, data)
    if S.fail.live then return false end
    S.live[kind] = S.live[kind] or {}
    S.live[kind][id] = row(data)
    return true
  end
  DB.q.livePut = q('livePut', function(kind, id, data)
    S.live[kind] = S.live[kind] or {}
    S.live[kind][id] = row(data)
  end)
  DB.q.liveDrop = q('liveDrop', function(kind, id) if S.live[kind] then S.live[kind][id] = nil end end)
  function DB.liveDrop(kind, id)
    if S.live[kind] then S.live[kind][id] = nil end
    return true
  end
  function DB.auditAdd(who, what, detail) S.audit[#S.audit + 1] = { who = who, what = what, detail = detail } end
  function DB.audit(_, most) return S.audit, most end
  function DB.outfits(charId, job)
    local out = {}
    for _, o in pairs(S.outfits) do if o.charId == charId and o.job == job then out[#out + 1] = o end end
    table.sort(out, function(a, b) return a.id < b.id end)
    return out
  end
  function DB.outfit(id) return S.outfits[id] end
  function DB.outfitAdd(charId, job, name, model, pieces)
    local id = S.nextId
    S.nextId = id + 1
    S.outfits[id] = { id = id, charId = charId, job = job, name = name, model = model, pieces = pieces }
    return id
  end
  function DB.outfitUpdate(id, model, pieces) S.outfits[id].model, S.outfits[id].pieces = model, pieces return true end
  function DB.outfitRename(id, name) S.outfits[id].name = name return true end
  function DB.outfitDelete(id) S.outfits[id] = nil return true end
  function DB.uniforms(job)
    local out = {}
    for _, u in pairs(S.uniforms) do if u.job == job then out[#out + 1] = u end end
    table.sort(out, function(a, b) return a.id < b.id end)
    return out
  end
  function DB.uniform(id) return S.uniforms[id] end
  function DB.uniformAdd(job, name, model, minGrade, pieces)
    local id = S.nextId
    S.nextId = id + 1
    S.uniforms[id] = { id = id, job = job, name = name, model = model, minGrade = minGrade, pieces = pieces }
    return id
  end
  function DB.uniformDelete(id) S.uniforms[id] = nil return true end
  local function copy(v) return e.json.decode(e.json.encode(v)) end
  function DB.pOutfits(cid)
    local out = {}
    for _, o in pairs(S.pOutfits) do if o.citizenid == cid then out[#out + 1] = copy(o) end end
    table.sort(out, function(a, b) return a.outfitname < b.outfitname end)
    return out
  end
  function DB.pOutfit(id) return S.pOutfits[id] and copy(S.pOutfits[id]) end
  function DB.pOutfitAdd(cid, name, model, components, props)
    local id = S.nextId
    S.nextId = id + 1
    S.pOutfits[id] = { id = id, citizenid = cid, outfitname = name, model = model, components = copy(components), props = copy(props) }
    return id
  end
  function DB.pOutfitUpdate(id, components, props) S.pOutfits[id].components, S.pOutfits[id].props = copy(components), copy(props) return true end
  function DB.pOutfitRename(id, name) S.pOutfits[id].outfitname = name return true end
  function DB.pOutfitDelete(id) S.pOutfits[id] = nil return true end
  function DB.pOutfitCode(id) for c, oid in pairs(S.codes) do if oid == id then return c end end end
  function DB.pOutfitCodeAdd(id, c) S.codes[c] = id return true end
  function DB.pOutfitByCode(c) local id = S.codes[c] return id and S.pOutfits[id] and copy(S.pOutfits[id]) end
  function DB.oldLooks() return copy(S.oldLooks) end
  function DB.oldOutfits() return copy(S.oldOutfits) end
  function DB.oldBosses() return copy(S.oldBosses) end
  function DB.oldOutfitsPut(rows)
    S.outfitsBackup = S.outfitsBackup or copy(S.oldOutfits)
    for _, r in ipairs(rows) do
      for _, o in ipairs(S.oldOutfits) do
        if o.id == r.id then o.components, o.props = e.json.encode(r.components), e.json.encode(r.props) end
      end
    end
    return 'purefx_backup_player_outfits'
  end
  function DB.grantsAdd(rows)
    local added = 0
    for _, r in ipairs(rows) do
      if not S.grants[r.charId] then
        S.grants[r.charId] = { g = r.g, worn = copy(r.worn), pieces = copy(r.pieces), given = false }
        added = added + 1
      end
    end
    return added
  end
  function DB.grantsGiven()
    local n = 0
    for _, r in pairs(S.grants) do if r.given then n = n + 1 end end
    return n
  end
  function DB.grant(charId)
    local r = S.grants[charId]
    return r and not r.given and { g = r.g, worn = copy(r.worn), pieces = copy(r.pieces) } or nil
  end
  function DB.grantTake(charId)
    local r = S.grants[charId]
    if not r or r.given then return false end
    r.given = true
    return true
  end
  e.DB = DB
  return S
end

function F.inventory(e, opts)
  opts = opts or {}
  local I = { bag = {}, size = opts.size or 10, fail = {}, used = nil, loaded = true }
  local function slots(src)
    I.bag[src] = I.bag[src] or {}
    return I.bag[src]
  end
  local function count(src)
    local n = 0
    for _ in pairs(slots(src)) do n = n + 1 end
    return n
  end
  function I.give(src, slot, piece) slots(src)[slot] = piece end
  function I.uids(src)
    local out = {}
    for _, p in pairs(slots(src)) do out[#out + 1] = p.uid end
    table.sort(out)
    return out
  end
  I.impl = {
    sealed = opts.sealed ~= false,
    ready = function() return true end,
    add = function(src, piece, slot)
      if opts.wait then e.Wait(opts.wait) end
      if I.fail.add or I.gone or count(src) >= I.size then return false end
      local at = slot and not slots(src)[slot] and slot
      if not at then
        at = 1
        while slots(src)[at] do at = at + 1 end
      end
      slots(src)[at] = piece
      return true
    end,
    take = function(src, slot, uid)
      if opts.wait then e.Wait(opts.wait) end
      local p = slots(src)[slot]
      if I.fail.take or not p or p.uid ~= uid then return nil end
      slots(src)[slot] = nil
      return p
    end,
    get = function(src, slot) return slots(src)[slot] end,
    list = function(src)
      if not I.loaded then return nil end
      local out = {}
      for s, p in pairs(slots(src)) do out[#out + 1] = { slot = s, piece = p } end
      table.sort(out, function(a, b) return a.slot < b.slot end)
      return out
    end,
    canCarry = function(src, pieces) return not I.fail.carry and count(src) + #pieces <= I.size end,
    onUse = function(fn) I.used = fn end,
    commit = function(_, queries)
      if opts.wait then e.Wait(opts.wait) end
      return e.DB.run(queries)
    end,
    savedIn = function() return {} end,
  }
  return I
end

function F.framework(e)
  local W = { chars = { [1] = 'A', [2] = 'B' }, money = {}, jobs = {}, admins = {}, refunds = 0, charges = {}, loaded = {}, unloaded = {} }
  W.impl = {
    getCharId = function(src) return W.chars[src] end,
    isCurrent = function(src, charId) return W.chars[src] == charId end,
    getMoney = function(src, account) return (W.money[src] or {})[account] or 0 end,
    charge = function(src, account, amount, reason)
      if W.chargeWait then e.Wait(W.chargeWait) end
      local m = W.money[src] or {}
      if (m[account] or 0) < amount then return false end
      m[account] = m[account] - amount
      W.charges[#W.charges + 1] = { src = src, account = account, amount = amount, reason = reason }
      return { src = src, account = account, amount = amount }
    end,
    refund = function(r, amount)
      W.refunds = W.refunds + 1
      local m = W.money[r.src] or {}
      m[r.account] = (m[r.account] or 0) + (amount or r.amount)
      return true
    end,
    getJob = function(src) return W.jobs[src] end,
    hasJob = function(src, name, grade, duty)
      local j = W.jobs[src]
      return j ~= nil and j.name == name and j.grade >= (grade or 0) and (not duty or j.onDuty == true)
    end,
    isAdmin = function(src) return W.admins[src] == true end,
    isDown = function(src) return W.down == src end,
    players = function()
      local out = {}
      for src in pairs(W.chars) do out[#out + 1] = src end
      table.sort(out)
      return out
    end,
    onLoaded = function(fn) W.loaded[#W.loaded + 1] = fn end,
    onUnloaded = function(fn) W.unloaded[#W.unloaded + 1] = fn end,
    ensureTable = function() return true end,
    getName = function(src) return 'Player ' .. src end,
  }
  return W
end

function F.ui(e)
  local U = { calls = {}, opts = {}, notices = {}, commands = {} }
  U.impl = {
    register = function(name, opts, fn) U.calls[name], U.opts[name] = fn, opts end,
    notify = function(src, kind, key, ...) U.notices[#U.notices + 1] = { src = src, kind = kind, key = key, args = { ... } } end,
    command = function(name, opts, fn) U.commands[name] = { opts = opts, fn = fn } end,
  }
  function U.call(name, src, ...)
    local r = e.spawn(U.calls[name], src, ...)
    e.advance(5000)
    return table.unpack(r.values, 1, r.values.n)
  end
  return U
end

return F
