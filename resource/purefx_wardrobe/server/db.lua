local RES = GetCurrentResourceName()

DB = { q = {} }

local TABLES = {
  { 'purefx_worn', [[CREATE TABLE IF NOT EXISTS `purefx_worn` (
    `uid` VARCHAR(16) NOT NULL PRIMARY KEY, `char_id` VARCHAR(64) NOT NULL, `slot` VARCHAR(16) NULL, `piece` LONGTEXT NOT NULL,
    `parked` TINYINT NOT NULL DEFAULT 0, UNIQUE KEY `char_slot` (`char_id`, `slot`))]] },
  { 'purefx_owned', [[CREATE TABLE IF NOT EXISTS `purefx_owned` (
    `uid` VARCHAR(16) NOT NULL PRIMARY KEY, `char_id` VARCHAR(64) NOT NULL, `piece` LONGTEXT NOT NULL, KEY `char_id` (`char_id`))]] },
  { 'purefx_made', [[CREATE TABLE IF NOT EXISTS `purefx_made` (
    `uid` VARCHAR(16) NOT NULL PRIMARY KEY, `stamp` VARCHAR(16) NOT NULL, `piece` LONGTEXT NOT NULL)]] },
  { 'purefx_outfits', [[CREATE TABLE IF NOT EXISTS `purefx_outfits` (
    `id` INT NOT NULL AUTO_INCREMENT PRIMARY KEY, `char_id` VARCHAR(64) NOT NULL, `job` VARCHAR(64) NOT NULL, `name` VARCHAR(160) NOT NULL,
    `model` VARCHAR(1) NOT NULL, `pieces` LONGTEXT NOT NULL, UNIQUE KEY `char_job_name` (`char_id`, `job`, `name`))]] },
  { 'purefx_uniforms', [[CREATE TABLE IF NOT EXISTS `purefx_uniforms` (
    `id` INT NOT NULL AUTO_INCREMENT PRIMARY KEY, `job` VARCHAR(64) NOT NULL, `name` VARCHAR(160) NOT NULL, `model` VARCHAR(1) NOT NULL,
    `min_grade` INT NOT NULL DEFAULT 0, `pieces` LONGTEXT NOT NULL, KEY `job` (`job`))]] },
  { 'purefx_peds', [[CREATE TABLE IF NOT EXISTS `purefx_peds` (
    `char_id` VARCHAR(64) NOT NULL PRIMARY KEY, `model` VARCHAR(64) NOT NULL)]] },
  { 'purefx_grants', [[CREATE TABLE IF NOT EXISTS `purefx_grants` (
    `char_id` VARCHAR(64) NOT NULL PRIMARY KEY, `model` VARCHAR(1) NOT NULL, `worn` LONGTEXT NOT NULL, `pieces` LONGTEXT NOT NULL,
    `given` TINYINT NOT NULL DEFAULT 0)]] },
  { 'player_outfits', [[CREATE TABLE IF NOT EXISTS `player_outfits` (
    `id` INT NOT NULL AUTO_INCREMENT PRIMARY KEY, `citizenid` VARCHAR(50) DEFAULT NULL, `outfitname` VARCHAR(50) NOT NULL,
    `model` VARCHAR(50) DEFAULT NULL, `props` VARCHAR(1000) DEFAULT NULL, `components` VARCHAR(1500) DEFAULT NULL,
    UNIQUE KEY `citizenid_outfitname_model` (`citizenid`, `outfitname`, `model`))]] },
  { 'player_outfit_codes', [[CREATE TABLE IF NOT EXISTS `player_outfit_codes` (
    `id` INT NOT NULL AUTO_INCREMENT PRIMARY KEY, `outfitid` INT NOT NULL, `code` VARCHAR(50) NOT NULL DEFAULT '',
    CONSTRAINT `FK_player_outfit_codes_player_outfits` FOREIGN KEY (`outfitid`) REFERENCES `player_outfits` (`id`) ON DELETE CASCADE ON UPDATE CASCADE)]] },
  { 'purefx_prices', [[CREATE TABLE IF NOT EXISTS `purefx_prices` (`key` VARCHAR(120) NOT NULL PRIMARY KEY, `price` INT NOT NULL)]] },
  { 'purefx_starter', [[CREATE TABLE IF NOT EXISTS `purefx_starter` (
    `char_id` VARCHAR(64) NOT NULL PRIMARY KEY, `outfit` LONGTEXT NOT NULL, `given` TINYINT NOT NULL DEFAULT 0)]] },
  { 'purefx_moves', [[CREATE TABLE IF NOT EXISTS `purefx_moves` (`id` VARCHAR(120) NOT NULL PRIMARY KEY)]] },
  { 'purefx_backup', [[CREATE TABLE IF NOT EXISTS `purefx_backup` (
    `id` INT NOT NULL AUTO_INCREMENT PRIMARY KEY, `move_id` VARCHAR(120) NOT NULL, `tbl` VARCHAR(64) NOT NULL, `row_key` VARCHAR(512) NOT NULL,
    `col` VARCHAR(64) NOT NULL, `old` LONGTEXT NOT NULL, KEY `move_id` (`move_id`))]] },
  { 'purefx_live', [[CREATE TABLE IF NOT EXISTS `purefx_live` (
    `kind` VARCHAR(16) NOT NULL, `id` VARCHAR(120) NOT NULL, `data` LONGTEXT NOT NULL, PRIMARY KEY (`kind`, `id`))]] },
  { 'purefx_drafts', [[CREATE TABLE IF NOT EXISTS `purefx_drafts` (
    `char_id` VARCHAR(64) NOT NULL, `kind` VARCHAR(16) NOT NULL, `data` LONGTEXT NOT NULL,
    `at` TIMESTAMP NOT NULL DEFAULT CURRENT_TIMESTAMP ON UPDATE CURRENT_TIMESTAMP, PRIMARY KEY (`char_id`, `kind`))]] },
  { 'purefx_audit', [[CREATE TABLE IF NOT EXISTS `purefx_audit` (
    `id` INT NOT NULL AUTO_INCREMENT PRIMARY KEY, `at` TIMESTAMP NOT NULL DEFAULT CURRENT_TIMESTAMP, `who` VARCHAR(160) NOT NULL,
    `what` VARCHAR(40) NOT NULL, `detail` LONGTEXT NOT NULL)]] },
}

function DB.ensure()
  for _, t in ipairs(TABLES) do
    local ok, why = Bridge.framework.ensureTable(t[1], t[2])
    if not ok then print(('^1[%s] table %s: %s^0'):format(RES, t[1], tostring(why))) end
  end
end

local function q(sql, build)
  return function(...) return { query = sql, values = build(...) } end
end

DB.q.wornAdd = q('INSERT INTO `purefx_worn` (`uid`, `char_id`, `slot`, `piece`) VALUES (?, ?, ?, ?)',
  function(uid, charId, slot, piece) return { uid, charId, slot, json.encode(piece) } end)
DB.q.wornReal = q('INSERT INTO `purefx_worn` (`uid`, `char_id`, `slot`, `piece`) VALUES ((SELECT `uid` FROM `purefx_made` WHERE `uid` = ? AND `stamp` = ?), ?, ?, ?)',
  function(uid, stamp, charId, slot, piece) return { uid, stamp, charId, slot, json.encode(piece) } end)
DB.q.wornFree = q('DELETE FROM `purefx_worn` WHERE `uid` = ? AND `slot` IS NULL', function(uid) return { uid } end)
DB.q.wornAway = q('UPDATE `purefx_worn` SET `slot` = NULL, `parked` = 0 WHERE `uid` = ? AND `char_id` = ?', function(uid, charId) return { uid, charId } end)
DB.q.wornDrop = q('DELETE FROM `purefx_worn` WHERE `uid` = ?', function(uid) return { uid } end)
DB.q.wornPark = q('INSERT INTO `purefx_worn` (`uid`, `char_id`, `slot`, `piece`, `parked`) VALUES (?, ?, NULL, ?, 1)',
  function(uid, charId, piece) return { uid, charId, json.encode(piece) } end)
DB.q.madePut = q('INSERT INTO `purefx_made` (`uid`, `stamp`, `piece`) VALUES (?, ?, ?) ON DUPLICATE KEY UPDATE `stamp` = VALUES(`stamp`), `piece` = VALUES(`piece`)',
  function(uid, stamp, piece) return { uid, stamp, json.encode(piece) } end)
DB.q.madeDrop = q('DELETE FROM `purefx_made` WHERE `uid` = ?', function(uid) return { uid } end)
DB.q.importDone = q('INSERT INTO `purefx_live` (`kind`, `id`, `data`) VALUES (?, ?, ?) ON DUPLICATE KEY UPDATE `data` = `data`',
  function(name) return { 'import', name, '{}' } end)
DB.q.ownedAdd = q('INSERT INTO `purefx_owned` (`uid`, `char_id`, `piece`) VALUES (?, ?, ?)',
  function(uid, charId, piece) return { uid, charId, json.encode(piece) } end)
DB.q.backup = q('INSERT INTO `purefx_backup` (`move_id`, `tbl`, `row_key`, `col`, `old`) VALUES (?, ?, ?, ?, ?)',
  function(move, tbl, key, col, old) return { move, tbl, json.encode(key), col, tostring(old) } end)
DB.q.moveDone = q('INSERT INTO `purefx_moves` (`id`) VALUES (?)', function(id) return { id } end)
DB.q.priceDrop = q('DELETE FROM `purefx_prices` WHERE `key` = ?', function(key) return { key } end)
DB.q.priceKeep = q('INSERT INTO `purefx_prices` (`key`, `price`) VALUES (?, ?) ON DUPLICATE KEY UPDATE `price` = `price`',
  function(key, price) return { key, price } end)

DB.q.liveDrop = q('DELETE FROM `purefx_live` WHERE `kind` = ? AND `id` = ?', function(kind, id) return { kind, id } end)
DB.q.livePut = q('INSERT INTO `purefx_live` (`kind`, `id`, `data`) VALUES (?, ?, ?) ON DUPLICATE KEY UPDATE `data` = VALUES(`data`)',
  function(kind, id, data) return { kind, id, json.encode(data) } end)
DB.q.liveKeep = q('INSERT INTO `purefx_live` (`kind`, `id`, `data`) VALUES (?, ?, ?) ON DUPLICATE KEY UPDATE `data` = `data`',
  function(kind, id, text) return { kind, id, text } end)

local function madeMany(pieces, tail)
  local values = {}
  for _, p in ipairs(pieces) do
    values[#values + 1] = p.uid
    values[#values + 1] = p.stamp
    values[#values + 1] = json.encode(p)
  end
  return { query = 'INSERT INTO `purefx_made` (`uid`, `stamp`, `piece`) VALUES ' .. ('(?, ?, ?), '):rep(#pieces - 1) .. '(?, ?, ?)' .. tail, values = values }
end

function DB.q.madeAdd(pieces) return madeMany(pieces, '') end

function DB.q.madeKeep(pieces) return madeMany(pieces, ' ON DUPLICATE KEY UPDATE `uid` = `uid`') end

function DB.q.replace(tbl, keys, column, row, text)
  local where, values, exact = {}, { text }, true
  for _, k in ipairs(keys) do
    if row[k] == nil then
      exact = false
      where[#where + 1] = ('`%s` IS NULL'):format(k)
    else
      where[#where + 1] = ('`%s` = ?'):format(k)
      values[#values + 1] = row[k]
    end
  end
  if not exact then
    where[#where + 1] = ('`%s` = ?'):format(column)
    values[#values + 1] = row[column]
  end
  return { query = ('UPDATE `%s` SET `%s` = ? WHERE %s'):format(tbl, column, table.concat(where, ' AND ')), values = values }
end

function DB.rows(tbl, columns, column, like)
  local list = {}
  for i, c in ipairs(columns) do list[i] = ('`%s`'):format(c) end
  local sql = ('SELECT %s FROM `%s`'):format(table.concat(list, ', '), tbl)
  if like then return MySQL.query.await(('%s WHERE `%s` LIKE ?'):format(sql, column), { like }) or {} end
  return MySQL.query.await(sql) or {}
end

function DB.movesDone()
  local out = {}
  for _, r in ipairs(DB.rows('purefx_moves', { 'id' })) do out[r.id] = true end
  return out
end

function DB.retake(uid, charId, slot, piece)
  return { DB.q.wornFree(uid), DB.q.wornAdd(uid, charId, slot, piece) }
end

function DB.wearFrom(uid, stamp, charId, slot, piece)
  return { DB.q.wornFree(uid), DB.q.wornReal(uid, stamp, charId, slot, piece) }
end

function DB.made(uid)
  local r = MySQL.single.await('SELECT `uid`, `stamp`, `piece` FROM `purefx_made` WHERE `uid` = ?', { uid })
  local ok, piece = pcall(json.decode, r and r.piece or '')
  return ok and type(piece) == 'table' and { uid = r.uid, stamp = r.stamp, piece = piece } or nil
end

function DB.imported(name)
  return MySQL.single.await('SELECT `id` FROM `purefx_live` WHERE `kind` = ? AND `id` = ?', { 'import', name }) ~= nil
end

function DB.parkIn(uid, charId, piece)
  return { DB.q.wornFree(uid), DB.q.wornPark(uid, charId, piece) }
end

function DB.run(queries)
  local ok, done = pcall(function() return MySQL.transaction.await(queries) end)
  return ok and done == true
end

local function decoded(rows, id)
  local out = {}
  for _, r in ipairs(rows or {}) do
    local ok, piece = pcall(json.decode, r.piece)
    if ok and type(piece) == 'table' then
      out[#out + 1] = { uid = r.uid, char = r.char_id, slot = r.slot, piece = piece, parked = r.parked == 1 or r.parked == true }
    else
      print(('^1[%s] %s: the saved piece %s cannot be read^0'):format(RES, id, tostring(r.uid)))
    end
  end
  return out
end

function DB.worn(charId)
  return decoded(MySQL.query.await('SELECT `uid`, `char_id`, `slot`, `piece`, `parked` FROM `purefx_worn` WHERE `char_id` = ?', { charId }), 'purefx_worn')
end

function DB.wornRow(uid)
  local r = MySQL.single.await('SELECT `char_id`, `slot` FROM `purefx_worn` WHERE `uid` = ?', { uid })
  return r and { char = r.char_id, slot = r.slot } or nil
end

function DB.wornAwayDelete(charId, keep)
  local but = #keep > 0 and ' AND `uid` NOT IN (' .. ('?, '):rep(#keep - 1) .. '?)' or ''
  MySQL.update.await('DELETE FROM `purefx_worn` WHERE `char_id` = ? AND `slot` IS NULL AND `parked` = 0' .. but, { charId, table.unpack(keep) })
end

function DB.wornAwayDeleteOne(uid)
  MySQL.update.await('DELETE FROM `purefx_worn` WHERE `uid` = ? AND `slot` IS NULL AND `parked` = 0', { uid })
end

function DB.wornAwayDeleteMany(uids)
  MySQL.update('DELETE FROM `purefx_worn` WHERE `slot` IS NULL AND `parked` = 0 AND `uid` IN (' .. ('?, '):rep(#uids - 1) .. '?)', uids)
end

function DB.owned(charId)
  return decoded(MySQL.query.await('SELECT `uid`, `char_id`, `piece` FROM `purefx_owned` WHERE `char_id` = ? ORDER BY `uid`', { charId }), 'purefx_owned')
end

function DB.ownedTake(uid, charId)
  return MySQL.update.await('DELETE FROM `purefx_owned` WHERE `uid` = ? AND `char_id` = ?', { uid, charId }) == 1
end

function DB.prices()
  local out = {}
  for _, r in ipairs(MySQL.query.await('SELECT `key`, `price` FROM `purefx_prices`') or {}) do out[r.key] = r.price end
  return out
end

function DB.setPrices(keys, price)
  for i = 1, #keys, 500 do
    local marks, values = {}, {}
    for j = i, math.min(i + 499, #keys) do
      marks[#marks + 1] = price and '(?, ?)' or '?'
      values[#values + 1] = keys[j]
      if price then values[#values + 1] = price end
    end
    local list = table.concat(marks, ', ')
    if price then
      MySQL.query.await('INSERT INTO `purefx_prices` (`key`, `price`) VALUES ' .. list .. ' ON DUPLICATE KEY UPDATE `price` = VALUES(`price`)', values)
    else
      MySQL.query.await('DELETE FROM `purefx_prices` WHERE `key` IN (' .. list .. ')', values)
    end
  end
  return true
end

local function table_(text)
  local ok, d = pcall(json.decode, text or '')
  return ok and type(d) == 'table' and d or {}
end

function DB.starter(charId)
  local r = MySQL.single.await('SELECT `outfit`, `given` FROM `purefx_starter` WHERE `char_id` = ?', { charId })
  return r and { outfit = table_(r.outfit), given = r.given == 1 or r.given == true } or nil
end

function DB.starterAdd(charId, outfit, given)
  return MySQL.update.await('INSERT IGNORE INTO `purefx_starter` (`char_id`, `outfit`, `given`) VALUES (?, ?, ?)', { charId, json.encode(outfit), given and 1 or 0 }) == 1
end

function DB.starterGiven(charId)
  return MySQL.update.await('UPDATE `purefx_starter` SET `given` = 1 WHERE `char_id` = ? AND `given` = 0', { charId }) == 1
end

local OLD_LOOKS = {
  skins = 'SELECT `citizenid`, `model`, `skin` FROM `playerskins` WHERE `active` = 1',
  esx = 'SELECT `identifier` AS `citizenid`, NULL AS `model`, `skin` FROM `users` WHERE `skin` IS NOT NULL',
}
local OUTFITS_BACKUP = 'purefx_backup_player_outfits'

local function hasTable(name)
  return (tonumber(MySQL.scalar.await('SELECT COUNT(*) FROM information_schema.tables WHERE table_schema = DATABASE() AND table_name = ?', { name })) or 0) > 0
end

function DB.oldLooks(kind) return OLD_LOOKS[kind] and MySQL.query.await(OLD_LOOKS[kind]) or {} end

function DB.oldOutfits() return MySQL.query.await('SELECT `id`, `citizenid`, `model`, `components`, `props` FROM `player_outfits`') or {} end

function DB.oldBosses()
  if not hasTable('management_outfits') then return {} end
  return MySQL.query.await('SELECT `job_name`, `type`, `minrank`, `name`, `gender`, `model`, `components`, `props` FROM `management_outfits`') or {}
end

function DB.oldOutfitsPut(rows)
  if #rows == 0 then return OUTFITS_BACKUP end
  if not hasTable(OUTFITS_BACKUP) then MySQL.query.await('CREATE TABLE `' .. OUTFITS_BACKUP .. '` AS SELECT `id`, `components`, `props` FROM `player_outfits`') end
  local list = {}
  for i, r in ipairs(rows) do list[i] = { query = 'UPDATE `player_outfits` SET `components` = ?, `props` = ? WHERE `id` = ?', values = { json.encode(r.components), json.encode(r.props), r.id } } end
  return MySQL.transaction.await(list) and OUTFITS_BACKUP or nil
end

function DB.grantsAdd(rows)
  local added = 0
  for _, r in ipairs(rows) do
    added = added + (MySQL.update.await('INSERT IGNORE INTO `purefx_grants` (`char_id`, `model`, `worn`, `pieces`) VALUES (?, ?, ?, ?)', { r.charId, r.g, json.encode(r.worn), json.encode(r.pieces) }) or 0)
  end
  return added
end

function DB.grantsGiven() return tonumber(MySQL.scalar.await('SELECT COUNT(*) FROM `purefx_grants` WHERE `given` = 1')) or 0 end

function DB.grant(charId)
  local r = MySQL.single.await('SELECT `model`, `worn`, `pieces` FROM `purefx_grants` WHERE `char_id` = ? AND `given` = 0', { charId })
  return r and { g = r.model, worn = table_(r.worn), pieces = table_(r.pieces) } or nil
end

function DB.ped(charId)
  local r = MySQL.single.await('SELECT `model` FROM `purefx_peds` WHERE `char_id` = ?', { charId })
  return r and r.model or nil
end

function DB.pedPut(charId, model)
  return MySQL.update.await('INSERT INTO `purefx_peds` (`char_id`, `model`) VALUES (?, ?) ON DUPLICATE KEY UPDATE `model` = VALUES(`model`)', { charId, model }) ~= nil
end

function DB.pedDrop(charId) return MySQL.update.await('DELETE FROM `purefx_peds` WHERE `char_id` = ?', { charId }) ~= nil end

function DB.grantTake(charId) return MySQL.update.await('UPDATE `purefx_grants` SET `given` = 1 WHERE `char_id` = ? AND `given` = 0', { charId }) == 1 end

function DB.live()
  local out = {}
  for _, r in ipairs(DB.rows('purefx_live', { 'kind', 'id', 'data' })) do
    out[r.kind] = out[r.kind] or {}
    out[r.kind][r.id] = table_(r.data)
  end
  return out
end

function DB.liveSet(kind, id, data)
  MySQL.update.await('INSERT INTO `purefx_live` (`kind`, `id`, `data`) VALUES (?, ?, ?) ON DUPLICATE KEY UPDATE `data` = VALUES(`data`)', { kind, id, json.encode(data) })
  return true
end

function DB.liveDrop(kind, id)
  MySQL.update.await('DELETE FROM `purefx_live` WHERE `kind` = ? AND `id` = ?', { kind, id })
  return true
end

function DB.auditAdd(who, what, detail)
  MySQL.insert.await('INSERT INTO `purefx_audit` (`who`, `what`, `detail`) VALUES (?, ?, ?)', { who:sub(1, 160), what, json.encode(detail) })
end

function DB.audit(before, most)
  local sql = 'SELECT `id`, UNIX_TIMESTAMP(`at`) AS `at`, `who`, `what`, `detail` FROM `purefx_audit` WHERE `id` < ? ORDER BY `id` DESC LIMIT ?'
  return MySQL.query.await(sql, { before or 2147483647, most }) or {}
end

local function outfit(r)
  return { id = r.id, charId = r.char_id, job = r.job, name = r.name, model = r.model, pieces = table_(r.pieces) }
end

function DB.outfits(charId, job)
  local out = {}
  for _, r in ipairs(MySQL.query.await('SELECT * FROM `purefx_outfits` WHERE `char_id` = ? AND `job` = ? ORDER BY `name`', { charId, job }) or {}) do out[#out + 1] = outfit(r) end
  return out
end

function DB.outfit(id)
  local r = MySQL.single.await('SELECT * FROM `purefx_outfits` WHERE `id` = ?', { id })
  return r and outfit(r) or nil
end

function DB.outfitAdd(charId, job, name, model, pieces)
  return MySQL.insert.await('INSERT INTO `purefx_outfits` (`char_id`, `job`, `name`, `model`, `pieces`) VALUES (?, ?, ?, ?, ?)', { charId, job, name, model, json.encode(pieces) })
end

function DB.outfitUpdate(id, model, pieces)
  MySQL.update.await('UPDATE `purefx_outfits` SET `model` = ?, `pieces` = ? WHERE `id` = ?', { model, json.encode(pieces), id })
  return true
end

function DB.outfitRename(id, name)
  MySQL.update.await('UPDATE `purefx_outfits` SET `name` = ? WHERE `id` = ?', { name, id })
  return true
end

local function pOutfit(r)
  return { id = r.id, citizenid = r.citizenid, outfitname = r.outfitname, model = r.model, components = json.decode(r.components or '[]') or {}, props = json.decode(r.props or '[]') or {} }
end

function DB.pOutfits(cid)
  local out = {}
  for _, r in ipairs(MySQL.query.await('SELECT * FROM `player_outfits` WHERE `citizenid` = ? ORDER BY `outfitname`', { cid }) or {}) do out[#out + 1] = pOutfit(r) end
  return out
end

function DB.pOutfit(id)
  local r = MySQL.single.await('SELECT * FROM `player_outfits` WHERE `id` = ?', { id })
  return r and pOutfit(r) or nil
end

function DB.pOutfitAdd(cid, name, model, components, props)
  return MySQL.insert.await('INSERT INTO `player_outfits` (`citizenid`, `outfitname`, `model`, `components`, `props`) VALUES (?, ?, ?, ?, ?)', { cid, name, model, json.encode(components), json.encode(props) })
end

function DB.pOutfitUpdate(id, components, props)
  MySQL.update.await('UPDATE `player_outfits` SET `components` = ?, `props` = ? WHERE `id` = ?', { json.encode(components), json.encode(props), id })
  return true
end

function DB.pOutfitRename(id, name)
  MySQL.update.await('UPDATE `player_outfits` SET `outfitname` = ? WHERE `id` = ?', { name, id })
  return true
end

function DB.pOutfitDelete(id)
  MySQL.update.await('DELETE FROM `player_outfits` WHERE `id` = ?', { id })
  return true
end

function DB.pOutfitCode(id)
  local r = MySQL.single.await('SELECT `code` FROM `player_outfit_codes` WHERE `outfitid` = ?', { id })
  return r and r.code or nil
end

function DB.pOutfitCodeAdd(id, code)
  return MySQL.insert.await('INSERT INTO `player_outfit_codes` (`outfitid`, `code`) VALUES (?, ?)', { id, code }) ~= nil
end

function DB.pOutfitByCode(code)
  local r = MySQL.single.await('SELECT o.* FROM `player_outfit_codes` c JOIN `player_outfits` o ON o.`id` = c.`outfitid` WHERE c.`code` = ?', { code })
  return r and pOutfit(r) or nil
end

local function uniform(r)
  return { id = r.id, job = r.job, name = r.name, model = r.model, minGrade = r.min_grade, pieces = json.decode(r.pieces) or {} }
end

function DB.uniforms(job)
  local out = {}
  for _, r in ipairs(MySQL.query.await('SELECT * FROM `purefx_uniforms` WHERE `job` = ? ORDER BY `id`', { job }) or {}) do out[#out + 1] = uniform(r) end
  return out
end

function DB.uniform(id)
  local r = MySQL.single.await('SELECT * FROM `purefx_uniforms` WHERE `id` = ?', { id })
  return r and uniform(r) or nil
end

function DB.uniformAdd(job, name, model, minGrade, pieces)
  return MySQL.insert.await('INSERT INTO `purefx_uniforms` (`job`, `name`, `model`, `min_grade`, `pieces`) VALUES (?, ?, ?, ?, ?)', { job, name, model, minGrade, json.encode(pieces) })
end

function DB.uniformDelete(id)
  MySQL.update.await('DELETE FROM `purefx_uniforms` WHERE `id` = ?', { id })
  return true
end

function DB.outfitDelete(id)
  MySQL.update.await('DELETE FROM `purefx_outfits` WHERE `id` = ?', { id })
  return true
end
