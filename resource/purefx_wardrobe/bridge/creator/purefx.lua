Bridge.define('creator', 'purefx', {
  version = 'PureFX',

  server = function() return {} end,

  client = function()
    local onDone, done = Bridge.listeners()
    local onApplied, applied = Bridge.listeners()

    local function open()
      return Creator.edit(false, function()
        applied()
        done()
      end)
    end

    Bridge.onReady(function()
      if Bridge.names.framework == 'whip' then
        local spawns = 0
        AddEventHandler('whip_core:player:spawned', function()
          spawns = spawns + 1
          applied()
          if spawns > 1 then done() end
        end)
        AddEventHandler('whip_core:player:logout', function() spawns = 0 end)
        return
      end
      Bridge.framework.onLoaded(function()
        local info = Bridge.ui.call('lookGet')
        local head = type(info) == 'table' and Look.clean(info.head)
        if head then
          Ped.setHead(PlayerPedId(), head)
          applied()
          done()
        elseif not open() then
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
    }
  end,
})
