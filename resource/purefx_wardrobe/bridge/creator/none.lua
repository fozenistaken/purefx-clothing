Bridge.define('creator', 'none', {
  version = 'no character creator',

  client = function()
    return {
      onDone = function() end,
      onApplied = function() end,
      isOpen = function() return false end,
      canReopen = function() return false end,
      reopen = function() end,
    }
  end,
})
