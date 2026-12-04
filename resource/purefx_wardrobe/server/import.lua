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
local FRAMEWORK = { qbox = 'skins', qbcore = 'skins', esx = 'esx' }

local function decode(s)
  local ok, v = pcall(json.decode, s or '')
  return ok and v or nil
end

local function hasBackup(t)
  return (tonumber(MySQL.scalar.await('SELECT COUNT(*) FROM information_schema.tables WHERE table_schema = DATABASE() AND table_name = ?', { t.backup })) or 0) > 0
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
  Bridge.ui.command('importlooks', { help = L('import_help'), params = { { name = 'mode', type = 'string', help = 'check, run or undo' } } }, function(src, args)
    if src > 0 and not Bridge.framework.isAdmin(src) then return end
    local mode = MODES[args.mode]
    if not mode then return tell(src, 'error', 'import_help') end
    local t = TABLES[FRAMEWORK[Bridge.names.framework]]
    if not t then return tell(src, 'error', 'import_none') end
    if mode(src, t) then Audit.add(src > 0 and Audit.admin(src) or 'console', 'importlooks', { n = 1, args.mode }) end
  end)
end)
