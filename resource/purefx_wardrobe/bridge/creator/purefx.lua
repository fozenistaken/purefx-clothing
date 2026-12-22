local SCREEN = 'purefx_creator'

Bridge.define('creator', 'purefx', {
  version = 'PureFX',

  server = function() return {} end,

  client = function()
    local onDone, done = Bridge.listeners()
    local onApplied, applied = Bridge.listeners()
    local handed

    local function open(info)
      return Creator.edit(false, function()
        applied()
        done()
      end, nil, info)
    end

    local function settled()
      if not handed then return end
      local info = Creator.info()
      local d = type(info.draft) == 'table' and info.draft
      local head = d and d.step == 'done' and Look.clean(d.head)
      if not head then
        if not open(info) then done() end
        return
      end
      Whip.core:SetScreenOpen(false, SCREEN)
      local ok, why = Whip.core:FinishNewCharacter(Look.toWhip(head, handed))
      if not ok then
        print(('^1[%s] WHIP did not take the new character: %s^0'):format(GetCurrentResourceName(), tostring(why)))
        return
      end
      handed = nil
      Bridge.ui.call('lookDone')
    end

    Bridge.onReady(function()
      local whip = Bridge.names.framework == 'whip'
      if whip then
        local spawns = 0
        AddEventHandler('whip_core:player:spawned', function()
          spawns = spawns + 1
          applied()
          if spawns > 1 and not Creator.open then done() end
        end)
        AddEventHandler('whip_core:player:logout', function() spawns, handed = 0, nil end)
        AddEventHandler('whip_core:appearance:creatorHandoff', function(d)
          if type(d) ~= 'table' or d.resource ~= GetCurrentResourceName() or type(d.appearance) ~= 'table' then return end
          handed = d.appearance
          Whip.core:SetScreenOpen(true, SCREEN)
          local info = Creator.info()
          if type(info.draft) == 'table' and info.draft.step == 'done' then
            done()
          elseif not open(info) then
            done()
          end
        end)
      end
      Bridge.framework.onLoaded(function()
        if whip then return end
        local info = Creator.info()
        local head = Look.clean(info.head)
        if type(info.draft) == 'table' then
          if not open(info) then done() end
        elseif head then
          Ped.setHead(PlayerPedId(), head)
          applied()
          done()
        elseif not open(info) then
          done()
        end
      end)
    end)

    return {
      onDone = onDone,
      onApplied = onApplied,
      isOpen = function() return Creator.open end,
      canReopen = function() return true end,
      reopen = function()
        if not open() then done() end
      end,
      settled = settled,
    }
  end,
})
