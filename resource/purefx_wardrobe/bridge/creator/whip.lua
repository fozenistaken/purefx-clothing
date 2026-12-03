local PARTS = { 'face', 'tattoos' }

Bridge.define('creator', 'whip', {
  version = 'whip_core 1.6.0',

  server = function()
    Bridge.onReady(function()
      Bridge.ui.register('creatorLook', { rate = 1000 }, function(src, look)
        if not Starter.needed(src) then return false, 'done' end
        if type(look) ~= 'table' then return false, 'failed' end
        return Whip.core:SetPlayerAppearance(src, look, { only = PARTS }) == true
      end)
    end)
    return {}
  end,

  client = function()
    local onDone, done = Bridge.listeners()
    local onApplied, applied = Bridge.listeners()
    local spawns, open = 0, false

    AddEventHandler('whip_core:player:spawned', function()
      spawns = spawns + 1
      applied()
      if spawns > 1 then done() end
    end)
    AddEventHandler('whip_core:player:logout', function() spawns, open = 0, false end)

    return {
      onDone = onDone,
      onApplied = onApplied,
      isOpen = function() return open or Bridge.creatorShows() end,
      canReopen = function() return true end,
      reopen = function()
        open = Whip.core:EditAppearance({
          only = PARTS,
          onSave = function(look) return Bridge.ui.call('creatorLook', look) end,
          onClose = function()
            open = false
            applied()
            done()
          end,
        }) == true
        if not open then done() end
      end,
    }
  end,
})
