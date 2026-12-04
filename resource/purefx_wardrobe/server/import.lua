local TABLES = {
  skins = {
    backup = 'purefx_backup_playerskins', key = 'id',
    select = 'SELECT `id`, `model`, `skin` FROM `playerskins`',
    copy = 'CREATE TABLE `purefx_backup_playerskins` AS SELECT `id`, `model`, `skin` FROM `playerskins`',
    put = 'UPDATE `playerskins` SET `skin` = ?, `model` = ? WHERE `id` = ?',
    undo = 'UPDATE `playerskins` p JOIN `purefx_backup_playerskins` b ON b.`id` = p.`id` SET p.`skin` = b.`skin`, p.`model` = b.`model`',
  },
  esx = {
    backup = 'purefx_backup_users', key = 'identifier',
    select = 'SELECT `identifier`, `skin` FROM `users`',
    copy = 'CREATE TABLE `purefx_backup_users` AS SELECT `identifier`, `skin` FROM `users`',
    put = 'UPDATE `users` SET `skin` = ? WHERE `identifier` = ?',
    undo = 'UPDATE `users` u JOIN `purefx_backup_users` b ON b.`identifier` = u.`identifier` SET u.`skin` = b.`skin`',
  },
}
local FRAMEWORK = { qbox = 'skins', qbcore = 'skins', esx = 'esx', ox_core = 'skins' }

local function decode(s)
  local ok, v = pcall(json.decode, s or '')
  return ok and v or nil
end

local function hasBackup(t)
  local n = MySQL.scalar.await('SELECT COUNT(*) FROM information_schema.tables WHERE table_schema = DATABASE() AND table_name = ?', { t.backup })
  return (tonumber(n) or 0) > 0
end

local function scan(t)
  local count, todo = { total = 0, illenium = 0, qb = 0, esx = 0, unread = 0 }, {}
  for _, r in ipairs(MySQL.query.await(t.select) or {}) do
    count.total = count.total + 1
    local skin = decode(r.skin)
    local kind = Convert.kind(skin, r.model)
    if not kind then
      count.unread = count.unread + 1
    else
      count[kind] = count[kind] + 1
      if kind ~= 'illenium' then
        local look = kind == 'qb' and Convert.qb(skin, r.model) or Convert.esx(skin)
        local values = t.key == 'id' and { json.encode(look), look.model, r.id } or { json.encode(look), r.identifier }
        todo[#todo + 1] = { query = t.put, values = values }
      end
    end
  end
  return count, todo
end

local function tell(src, kind, key, ...)
  if src > 0 then Bridge.ui.notify(src, kind, key, ...) else print(L(key, ...)) end
end

local SHOP = { clothing = 'Store', barber = 'Barber', tattoo = 'Tattoo', surgeon = 'Surgeon' }
local NEAR = 1.5

local function illeniumConfig()
  local src = LoadResourceFile('illenium-appearance', 'shared/config.lua')
  if not src then return nil end
  local env = setmetatable({ Config = {} }, { __index = _G })
  local fn = load(src, '@illenium-appearance/shared/config.lua', 't', env)
  return fn and pcall(fn) and env.Config or nil
end

local function radiusOf(size)
  if not size then return 3.0 end
  return math.max(1.0, math.min(10.0, math.max(size.x, size.y) / 2 + 0.0))
end

local function taken(list, coords)
  for _, p in ipairs(list) do
    local dx, dy, dz = p.coords.x - coords.x, p.coords.y - coords.y, p.coords.z - coords.z
    if dx * dx + dy * dy + dz * dz <= NEAR * NEAR then return true end
  end
  return false
end

local function existing(name)
  if name == 'Store' then return Live.stores() end
  if name == 'Room' then return Live.rooms() end
  return Live.shops(name:lower())
end

local function placesPlan(cfg)
  local plan, c = {}, { Store = 0, Barber = 0, Tattoo = 0, Surgeon = 0, Room = 0, exists = 0, locked = 0, unknown = 0 }
  local function add(name, data)
    if taken(existing(name), data.coords) then
      c.exists = c.exists + 1
    else
      c[name] = c[name] + 1
      plan[#plan + 1] = { call = 'set' .. name, data = data }
    end
  end
  for _, s in ipairs(cfg.Stores or {}) do
    local name = SHOP[s.type]
    if not name then c.unknown = c.unknown + 1
    elseif s.job or s.gang then c.locked = c.locked + 1
    else
      local data = { coords = s.coords, radius = radiusOf(s.size) }
      if s.showBlip == false then data.blip = false end
      add(name, data)
    end
  end
  for _, r in ipairs(cfg.ClothingRooms or {}) do
    if r.job then add('Room', { coords = r.coords, radius = radiusOf(r.size), job = r.job, minGrade = 0, onDutyOnly = cfg.OnDutyOnlyClothingRooms == true })
    else c.locked = c.locked + 1 end
  end
  return plan, c, #(cfg.PlayerOutfitRooms or {})
end

local function placesReport(src, run)
  local cfg = illeniumConfig()
  if not cfg then return tell(src, 'error', 'import_no_illenium') end
  local plan, c, outfitRooms = placesPlan(cfg)
  if not run then
    return tell(src, 'success', 'import_places', #plan, c.Store, c.Barber, c.Tattoo, c.Surgeon, c.Room, c.exists, c.locked, c.unknown, outfitRooms)
  end
  local added = 0
  for _, p in ipairs(plan) do
    if Api.call(p.call, { by = src > 0 and src or nil }, nil, p.data) then added = added + 1 end
  end
  tell(src, 'success', 'import_places_done', added, #plan)
  return true
end

local PLACES = {
  places = function(src) return placesReport(src, false) end,
  placesrun = function(src) return placesReport(src, true) end,
}

local MODES = {
  check = function(src, t)
    local c = scan(t)
    tell(src, 'success', 'import_report', c.total, c.illenium, c.qb + c.esx, c.qb, c.esx, c.unread)
  end,
  run = function(src, t)
    if not hasBackup(t) then MySQL.update.await(t.copy) end
    local _, todo = scan(t)
    if #todo > 0 and not MySQL.transaction.await(todo) then return tell(src, 'error', 'failed') end
    tell(src, 'success', 'import_done', #todo, t.backup)
    return true
  end,
  undo = function(src, t)
    if not hasBackup(t) then return tell(src, 'error', 'import_no_backup') end
    MySQL.update.await(t.undo)
    tell(src, 'success', 'import_undone', t.backup)
    return true
  end,
}

Bridge.onReady(function()
  Bridge.ui.command('importlooks', { help = L('import_help'), params = { { name = 'mode', type = 'string', help = 'check, run, undo, places, placesrun, clothes or clothesrun' } } }, function(src, args)
    if src > 0 and not Bridge.framework.isAdmin(src) then return end
    local mode, t = PLACES[args.mode] or OldClothes.MODES[args.mode], nil
    if not mode then
      mode, t = MODES[args.mode], TABLES[FRAMEWORK[Bridge.names.framework]]
      if not mode then return tell(src, 'error', 'import_help') end
      if not t then return tell(src, 'error', 'import_none') end
    end
    if mode(src, t) then Audit.add(src > 0 and Audit.admin(src) or 'console', 'importlooks', { n = 1, args.mode }) end
  end)
end)
