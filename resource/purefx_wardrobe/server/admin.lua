local RES = GetCurrentResourceName()

local function targetOf(id)
  local via = Config.AdminMenu.resolve
  if not via then return id end
  if GetResourceState(via.resource) ~= 'started' then return nil end
  return exports[via.resource][via.export](nil, id)
end

Bridge.onReady(function()
  Bridge.ui.command(Config.AdminMenu.command, {
    help = L('admin_menu_help'),
    params = { { name = 'id', type = 'number', help = L('admin_menu_param'), optional = true } },
  }, function(src, args)
    if src > 0 and not Bridge.framework.isAdmin(src) then return end
    local id = tonumber(args.id)
    local target = not id and src or targetOf(id)
    if not target or not Bridge.framework.getCharId(target) then
      if src > 0 then Bridge.ui.notify(src, 'error', 'player_not_found') end
      return
    end
    Audit.add(src > 0 and Audit.admin(src) or 'console', Config.AdminMenu.command, { n = 0 }, Audit.person(target))
    Store.grant(target)
    TriggerClientEvent(RES .. ':adminOpen', target)
  end)
end)
