local RES = GetCurrentResourceName()

local granted, names = {}, nil

local function known()
  if not names then
    names = {}
    local ok, list = pcall(json.decode, LoadResourceFile(RES, 'lists/peds.json') or '[]')
    for _, n in ipairs(ok and type(list) == 'table' and list or {}) do
      if type(n) == 'string' then names[n:lower()] = n:lower() end
    end
  end
  return names
end

local function selfAllowed(src)
  local allow, cid = Config.PedMenu.allow or {}, Bridge.framework.getCharId(src)
  for _, job in ipairs(allow.jobs or {}) do
    if Bridge.framework.hasJob(src, job, 0, false) then return true end
  end
  for _, ace in ipairs(allow.aces or {}) do
    if IsPlayerAceAllowed(src, ace) then return true end
  end
  for _, c in ipairs(allow.citizens or {}) do
    if cid and tostring(c) == cid then return true end
  end
  return false
end

local function open(src, args)
  local target = tonumber(args.id)
  if src > 0 then
    if Bridge.framework.isAdmin(src) then
      target = target or src
    elseif (not target or target == src) and selfAllowed(src) then
      target = src
    else
      return
    end
  end
  if not target then return end
  if not Bridge.framework.getCharId(target) then
    if src > 0 then Bridge.ui.notify(src, 'error', 'player_not_found') end
    return
  end
  Looks.allow(target, Config.PedMenu.minutes)
  granted[target] = GetGameTimer() + Config.PedMenu.minutes * 60000
  Audit.add(src > 0 and Audit.admin(src) or 'console', 'pedmenu', { n = 0 }, Audit.person(target))
  TriggerClientEvent(RES .. ':pedMenu', target)
end

local function set(src, model)
  local cid = Bridge.framework.getCharId(src)
  if not cid or (granted[src] or 0) < GetGameTimer() then return false, 'done' end
  if model == false then return DB.pedDrop(cid) end
  local name = type(model) == 'string' and #model <= 64 and known()[model:lower()]
  if not name then return false, 'failed' end
  return DB.pedPut(cid, name)
end

Bridge.onReady(function()
  Bridge.framework.onUnloaded(function(src) granted[src] = nil end)

  Bridge.ui.register('pedGet', { rate = 1000, dead = true }, function(src)
    local cid = Bridge.framework.getCharId(src)
    return cid and DB.ped(cid) or false
  end)
  Bridge.ui.register('pedSet', { rate = 500 }, set)
  local params = { { name = 'id', type = 'number', optional = true } }
  for _, name in ipairs({ Config.PedMenu.command, table.unpack(Config.PedMenu.aliases or {}) }) do
    Bridge.ui.command(name, { help = L('pedmenu_help'), params = params }, open)
  end
end)
