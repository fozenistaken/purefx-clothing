function Bridge.characters()
  local chars, loaded, unloaded = {}, {}, {}
  local C = {}

  function C.leave(src)
    local id = chars[src]
    if not id then return end
    chars[src] = nil
    for _, fn in ipairs(unloaded) do fn(src, id) end
  end

  function C.enter(src, id)
    id = tostring(id)
    C.leave(src)
    chars[src] = id
    for _, fn in ipairs(loaded) do fn(src, id) end
  end

  function C.known(src, id) chars[src] = tostring(id) end

  function C.fill(impl)
    impl.getCharId = function(src) return chars[src] end
    impl.isCurrent = function(src, id) return id ~= nil and chars[src] == id end
    impl.players = function()
      local out = {}
      for src in pairs(chars) do out[#out + 1] = src end
      return out
    end
    impl.onLoaded = function(fn) loaded[#loaded + 1] = fn end
    impl.onUnloaded = function(fn) unloaded[#unloaded + 1] = fn end
    impl.isAdmin = function(src) return IsPlayerAceAllowed(src, Config.AdminAce) end
    return impl
  end

  AddEventHandler('playerDropped', function() C.leave(source) end)

  return C
end

function Bridge.oxmysqlTable(_, sql)
  local ok, why = pcall(function() return MySQL.query.await(sql) end)
  if not ok then return false, tostring(why) end
  return true
end

function Bridge.listeners()
  local list = {}
  return function(fn) list[#list + 1] = fn end, function(...)
    for _, fn in ipairs(list) do fn(...) end
  end
end

function Bridge.jobFits(job, name, minGrade, onDutyOnly)
  return job ~= nil and job.name == name and job.grade >= (minGrade or 0) and (not onDutyOnly or job.onDuty)
end

local WATCH_STEP, CLOSED_STEPS = 500, 4

function Bridge.creatorShows()
  return IsNuiFocused() and GetRenderingCam() ~= -1 and not (Menu and Menu.isOpen())
end

function Bridge.onCreatorClosed(fn)
  CreateThread(function()
    local was, quiet = false, 0
    while true do
      Wait(WATCH_STEP)
      if Bridge.creatorShows() then
        was, quiet = true, 0
      elseif was then
        quiet = IsNuiFocused() and 0 or quiet + 1
        if quiet >= CLOSED_STEPS then
          was, quiet = false, 0
          fn()
        end
      end
    end
  end)
end

function Bridge.plainCreator(onDone, onApplied)
  return {
    onDone = onDone,
    onApplied = onApplied,
    isOpen = function() return Bridge.creatorShows() end,
    canReopen = function() return false end,
    reopen = function() end,
  }
end
