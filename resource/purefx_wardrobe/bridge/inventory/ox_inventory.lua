Bridge.define('inventory', 'ox_inventory', {
  version = 'ox_inventory 2.48.1',

  server = function()
    local ox = exports.ox_inventory
    local ITEM = Config.ItemName

    local function pieceOf(x)
      if x and x.name == ITEM and type(x.metadata) == 'table' and type(x.metadata.uid) == 'string' then return x.metadata end
    end

    local impl = { sealed = true }

    function impl.ready()
      local def = ox:Items(ITEM)
      if not def then return false, ("ox_inventory has no item '%s': add it to ox_inventory/data/items.lua, see README.md"):format(ITEM) end
      if def.stack ~= false then return false, ("the ox_inventory item '%s' needs stack = false, see README.md"):format(ITEM) end
      return true
    end

    function impl.add(src, piece, slot)
      local inv = type(slot) == 'number' and ox:GetInventory(src)
      return ox:AddItem(src, ITEM, 1, piece, inv and slot <= inv.slots and slot or nil) == true
    end

    function impl.get(src, slot)
      return type(slot) == 'number' and pieceOf(ox:GetSlot(src, slot)) or nil
    end

    function impl.take(src, slot, uid)
      local piece = impl.get(src, slot)
      if not piece or piece.uid ~= uid then return nil end
      return ox:RemoveItem(src, ITEM, 1, piece, slot) and piece or nil
    end

    function impl.list(src)
      if not ox:GetInventory(src) then return nil end
      local out = {}
      for _, x in pairs(ox:GetSlotsWithItem(src, ITEM) or {}) do
        local piece = pieceOf(x)
        if piece then out[#out + 1] = { slot = x.slot, piece = piece } end
      end
      table.sort(out, function(a, b) return a.slot < b.slot end)
      return out
    end

    function impl.canCarry(src, pieces)
      if #pieces == 0 then return true end
      local weight = 0
      for _, p in ipairs(pieces) do weight = weight + (p.weight or 0) end
      return ox:CanCarryItem(src, ITEM, #pieces, { weight = math.ceil(weight / #pieces) }) == true
    end

    function impl.onUse() end

    function impl.open(src) TriggerClientEvent('ox_inventory:openInventory', src) end

    function impl.commit(_, queries) return DB.run(queries) end

    function impl.savedIn()
      local out = { { table = 'ox_inventory', column = 'data', keys = { 'owner', 'name' }, meta = 'metadata' } }
      for _, t in ipairs(Bridge.framework.inventoryTables and Bridge.framework.inventoryTables() or {}) do out[#out + 1] = t end
      return out
    end

    return impl
  end,

  client = function()
    return {
      give = function(id, slot, n)
        exports.ox_inventory:giveItemToTarget(id, slot, n)
        return true
      end,
    }
  end,
})
