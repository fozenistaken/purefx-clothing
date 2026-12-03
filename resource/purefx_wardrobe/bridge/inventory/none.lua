Bridge.define('inventory', 'none', {
  version = 'own table',

  server = function()
    local numbers, uids = {}, {}
    local impl = { sealed = true }

    local function numberOf(src, uid)
      local mine = numbers[src] or { next = 1, of = {} }
      numbers[src] = mine
      if not mine.of[uid] then
        mine.of[uid] = mine.next
        uids[src] = uids[src] or {}
        uids[src][mine.next] = uid
        mine.next = mine.next + 1
      end
      return mine.of[uid]
    end

    local function owned(src)
      local charId = Bridge.framework.getCharId(src)
      return charId and DB.owned(charId) or nil
    end

    function impl.ready() return true end

    function impl.canCarry(src, pieces)
      local list = owned(src)
      return list ~= nil and #list + #pieces <= Config.MaxOwned
    end

    function impl.add(src, piece)
      if not impl.canCarry(src, { piece }) then return false end
      return DB.run({ DB.q.ownedAdd(piece.uid, Bridge.framework.getCharId(src), piece) })
    end

    function impl.list(src)
      local list = owned(src)
      if not list then return nil end
      local out = {}
      for _, r in ipairs(list) do out[#out + 1] = { slot = numberOf(src, r.uid), piece = r.piece } end
      return out
    end

    function impl.get(src, slot)
      local uid = uids[src] and uids[src][slot]
      if not uid then return nil end
      for _, r in ipairs(owned(src) or {}) do
        if r.uid == uid then return r.piece end
      end
    end

    function impl.take(src, slot, uid)
      local piece = impl.get(src, slot)
      if not piece or piece.uid ~= uid then return nil end
      return DB.ownedTake(uid, Bridge.framework.getCharId(src)) and piece or nil
    end

    function impl.onUse() end

    function impl.commit(_, queries) return DB.run(queries) end

    function impl.savedIn() return {} end

    AddEventHandler('playerDropped', function() numbers[source], uids[source] = nil, nil end)

    return impl
  end,
})
