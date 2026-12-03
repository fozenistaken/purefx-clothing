Bridge.define('creator', 'fivem-appearance', {
  version = 'fivem-appearance 1.3.1',

  client = function()
    local onDone, done = Bridge.listeners()
    local onApplied, applied = Bridge.listeners()
    Bridge.onCreatorClosed(function()
      applied()
      done()
    end)
    return Bridge.plainCreator(onDone, onApplied)
  end,
})
