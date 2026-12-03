Bridge.define('creator', 'esx_skin', {
  version = 'esx_skin of esx_core 1.16.4',

  server = function()
    Bridge.onReady(function()
      Bridge.ui.register('creatorSaved', { rate = 500 }, function(src)
        local skin, ok = exports.esx_skin:GetSkin(src)
        return ok == true and skin ~= nil
      end)
    end)
    return {}
  end,

  client = function()
    local onDone, done = Bridge.listeners()
    local onApplied, applied = Bridge.listeners()
    AddEventHandler('skinchanger:modelLoaded', function() applied() end)
    Bridge.onCreatorClosed(function()
      applied()
      if Bridge.ui.call('creatorSaved') == true then done() end
    end)
    return Bridge.plainCreator(onDone, onApplied)
  end,
})
