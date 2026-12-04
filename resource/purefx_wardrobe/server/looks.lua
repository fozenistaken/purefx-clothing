local RES = GetCurrentResourceName()

Looks = {}

local WHIP_TABS = {
  creator = { 'heritage', 'features', 'eyes', 'hair', 'eyebrows', 'beard', 'makeup', 'skin', 'chestHair' },
  barber = { 'hair', 'eyebrows', 'beard', 'makeup', 'chestHair' },
  surgeon = { 'features', 'eyes' },
  tattoo = { 'tattoos' },
}
local MODELS = { [`mp_m_freemode_01`] = 'mp_m_freemode_01', [`mp_f_freemode_01`] = 'mp_f_freemode_01' }

local STEPS = { 'parents', parents = true, face = true, hair = true, details = true, identity = true, done = true }

local open = {}

local function modelOf(src)
  local p = GetPlayerPed(src)
  return p and p ~= 0 and MODELS[GetEntityModel(p)] or nil
end

local function decode(s)
  local ok, v = pcall(json.decode, s or '')
  return ok and type(v) == 'table' and v or nil
end

local STORE = {
  whip = {
    get = function(src)
      local sheet = Whip.core:GetPlayer(src)
      local saved = sheet and sheet.metadata and sheet.metadata.appearance
      return saved and Look.fromWhip(saved)
    end,
    put = function(src, head, kind)
      local sheet = Whip.core:GetPlayer(src)
      local saved = sheet and sheet.metadata and sheet.metadata.appearance
      if type(saved) ~= 'table' then return false, 'failed' end
      local ok = Whip.core:SetPlayerAppearance(src, Look.toWhip(head, saved), { only = WHIP_TABS[kind] })
      return ok == true, ok ~= true and 'failed' or nil
    end,
  },
  skins = {
    get = function(src)
      local r = MySQL.single.await('SELECT `skin` FROM `playerskins` WHERE `citizenid` = ? AND `active` = 1', { Bridge.framework.getCharId(src) })
      return r and Look.clean(decode(r.skin))
    end,
    put = function(src, head)
      local cid, model = Bridge.framework.getCharId(src), modelOf(src)
      if not cid or not model then return false, 'failed' end
      local r = MySQL.single.await('SELECT `id`, `skin` FROM `playerskins` WHERE `citizenid` = ? AND `active` = 1', { cid })
      local skin = Look.merge(r and decode(r.skin) or { model = model }, head)
      if r then return MySQL.update.await('UPDATE `playerskins` SET `skin` = ? WHERE `id` = ?', { json.encode(skin), r.id }) == 1 end
      return MySQL.insert.await('INSERT INTO `playerskins` (`citizenid`, `model`, `skin`, `active`) VALUES (?, ?, ?, 1)', { cid, model, json.encode(skin) }) ~= nil
    end,
  },
  esx = {
    get = function(src)
      local r = MySQL.single.await('SELECT `skin` FROM `users` WHERE `identifier` = ?', { Bridge.framework.getCharId(src) })
      return r and Look.clean(decode(r.skin))
    end,
    put = function(src, head)
      local id, model = Bridge.framework.getCharId(src), modelOf(src)
      if not id or not model then return false, 'failed' end
      local r = MySQL.single.await('SELECT `skin` FROM `users` WHERE `identifier` = ?', { id })
      if not r then return false, 'failed' end
      local skin = Look.merge(decode(r.skin) or { model = model }, head)
      return MySQL.update.await('UPDATE `users` SET `skin` = ? WHERE `identifier` = ?', { json.encode(skin), id }) == 1
    end,
  },
}

local function store()
  local f = Bridge.names.framework
  return STORE[f == 'whip' and 'whip' or f == 'esx' and 'esx' or 'skins']
end

function Looks.get(src) return store().get(src) end

function Looks.put(src, head, kind)
  if not modelOf(src) then return false, 'failed' end
  return store().put(src, head, kind)
end

function Looks.allow(src) open[src] = true end

local function handedOff(src)
  local sheet = Bridge.names.framework == 'whip' and Whip.core:GetPlayer(src)
  return sheet and sheet.metadata and sheet.metadata.creatorPending == true or false
end

local function creating(src) return Bridge.names.creator == 'purefx' and (handedOff(src) or Starter.needed(src)) end

function Looks.mayEdit(src) return open[src] == true or creating(src) end

Drafts = {}

local function stepOf(steps, step) return type(step) == 'string' and steps[step] == true and step or steps[1] end

function Drafts.get(src, kind, steps)
  local cid = Bridge.framework.getCharId(src)
  local r = cid and MySQL.single.await('SELECT `data` FROM `purefx_drafts` WHERE `char_id` = ? AND `kind` = ?', { cid, kind })
  local d = r and decode(r.data)
  local head = d and Look.clean(d.head)
  return head and { head = head, step = stepOf(steps, d.step) } or nil
end

function Drafts.keep(src, kind, head, step, steps)
  local cid, clean = Bridge.framework.getCharId(src), Look.clean(head)
  if not cid or not clean then return false, 'failed' end
  local data = json.encode({ head = clean, step = stepOf(steps, step) })
  MySQL.update.await('INSERT INTO `purefx_drafts` (`char_id`, `kind`, `data`) VALUES (?, ?, ?) ON DUPLICATE KEY UPDATE `data` = VALUES(`data`)', { cid, kind, data })
  return true
end

function Drafts.drop(src, kind)
  local cid = Bridge.framework.getCharId(src)
  return cid ~= nil and MySQL.update.await('DELETE FROM `purefx_drafts` WHERE `char_id` = ? AND `kind` = ?', { cid, kind }) ~= nil
end

function Looks.draft(src) return Drafts.get(src, 'creator', STEPS) end

function Looks.keepDraft(src, head, step)
  if not creating(src) then return false, 'done' end
  return Drafts.keep(src, 'creator', head, step, STEPS)
end

local inside = {}

local function leaveBucket(src)
  local was = inside[src]
  if was == nil then return end
  inside[src] = nil
  SetPlayerRoutingBucket(src, was)
end

function Looks.bucket(src, on)
  if on ~= true then
    leaveBucket(src)
    return true
  end
  local opt = Config.CreatorOptions or {}
  if not opt.bucket or Bridge.names.framework == 'whip' or not creating(src) then return false, 'done' end
  if inside[src] == nil then
    inside[src] = GetPlayerRoutingBucket(src)
    SetPlayerRoutingBucket(src, opt.bucketFrom + src)
  end
  return true
end

function Looks.save(src, head)
  if not Looks.mayEdit(src) then return false, 'done' end
  local clean = Look.clean(head)
  if not clean then return false, 'failed' end
  if not Shops.fadeOk(src, clean.fade) then return false, 'fade' end
  if handedOff(src) then return Drafts.keep(src, 'creator', clean, 'done', STEPS) end
  local wasCreating = creating(src)
  local ok, why = Looks.put(src, clean, 'creator')
  if not ok then return false, why end
  open[src] = nil
  leaveBucket(src)
  if wasCreating then Drafts.drop(src, 'creator') end
  return true
end

AddEventHandler('playerDropped', function() open[source], inside[source] = nil, nil end)
AddEventHandler('onResourceStop', function(r)
  if r ~= RES then return end
  for src in pairs(inside) do leaveBucket(src) end
end)

Bridge.onReady(function()
  Bridge.ui.register('lookSave', { rate = 1000 }, Looks.save)
  Bridge.ui.register('lookDraft', { rate = 500 }, Looks.keepDraft)
  Bridge.ui.register('lookBucket', { rate = 500, dead = true }, Looks.bucket)
  Bridge.ui.register('lookDone', { rate = 1000 }, function(src)
    if Bridge.names.creator ~= 'purefx' then return false, 'done' end
    return Drafts.drop(src, 'creator')
  end)
  Bridge.ui.register('lookGet', { rate = 1000 }, function(src)
    return { head = Looks.get(src) or false, draft = creating(src) and Looks.draft(src) or false, name = Bridge.framework.getName(src) }
  end)
  Bridge.ui.command('charface', { help = L('creator_command_help'), params = { { name = 'id', type = 'number', optional = true } } }, function(src, args)
    if src > 0 and not Bridge.framework.isAdmin(src) then return end
    local target = tonumber(args.id) or src
    if not Bridge.framework.getCharId(target) or not modelOf(target) then
      if src > 0 then Bridge.ui.notify(src, 'error', 'player_not_found') end
      return
    end
    Audit.add(src > 0 and Audit.admin(src) or 'console', 'charface', { n = 0 }, Audit.person(target))
    Looks.allow(target)
    TriggerClientEvent(RES .. ':creatorOpen', target)
  end)
end)
