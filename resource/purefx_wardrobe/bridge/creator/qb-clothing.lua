Bridge.define('creator', 'qb-clothing', {
  version = 'qb-clothing 1.2.0',

  client = function()
    local onDone, done = Bridge.listeners()
    local onApplied, applied = Bridge.listeners()

    AddEventHandler('qb-clothing:client:onMenuClose', function()
      applied()
      done()
    end)
    RegisterNetEvent('qb-clothing:client:loadPlayerClothing', function(_, ped)
      if not ped or ped == PlayerPedId() then applied() end
    end)

    return {
      onDone = onDone,
      onApplied = onApplied,
      isOpen = function() return exports['qb-clothing']:IsCreatingCharacter() == true end,
      canReopen = function() return false end,
      reopen = function() end,
    }
  end,
})
