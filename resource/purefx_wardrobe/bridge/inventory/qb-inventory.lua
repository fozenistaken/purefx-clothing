local RES = GetCurrentResourceName()
local LOAD_WAIT = 10000
local LOAD_STEP = 100

Bridge.define('inventory', 'qb-inventory', {
  version = 'qb-inventory 2.2.3',

  server = function()
    local inv, core = exports['qb-inventory'], exports['qb-core']
    local ITEM = Config.ItemName
    local told = false

    local function pieceOf(x)
      if x and x.name == ITEM and type(x.info) == 'table' and type(x.info.uid) == 'string' then return x.info end
    end

    local impl = {}

    function impl.ready()
      local def = core:GetShared('Items', ITEM)
      if not def or def.name ~= ITEM then return false, ("qb-core has no item '%s': add it to qb-core/shared/items.lua, see README.md"):format(ITEM) end
      for _, field in ipairs({ 'unique', 'useable' }) do
        if not def[field] then return false, ("the qb-core item '%s' needs %s = true, see README.md"):format(ITEM, field) end
      end
      if not told then
        told = true
        print(("[%s] qb-inventory has one weight for all clothing: the weight of the item '%s' (%s)"):format(RES, ITEM, tostring(def.weight)))
      end
      return true
    end

    function impl.add(src, piece)
      return inv:AddItem(src, ITEM, 1, false, piece, RES) == true
    end

    function impl.get(src, slot)
      return type(slot) == 'number' and pieceOf(inv:GetItemBySlot(src, slot)) or nil
    end

    function impl.take(src, slot, uid)
      local piece = impl.get(src, slot)
      if not piece or piece.uid ~= uid then return nil end
      return inv:RemoveItem(src, ITEM, 1, slot, RES) == true and piece or nil
    end

    function impl.list(src)
      local items = inv:GetItemsByName(src, ITEM)
      if not items then return nil end
      local out = {}
      for _, x in pairs(items) do
        local piece = pieceOf(x)
        if piece then out[#out + 1] = { slot = x.slot, piece = piece } end
      end
      table.sort(out, function(a, b) return a.slot < b.slot end)
      return out
    end

    function impl.canCarry(src, pieces)
      if #pieces == 0 then return true end
      local _, free = inv:GetSlots(src)
      return (free or 0) >= #pieces and inv:CanAddItem(src, ITEM, #pieces) == true
    end

    function impl.onUse(fn)
      core:CreateUseableItem(ITEM, function(src, item) fn(src, item.slot) end)
    end

    function impl.open(src) inv:OpenInventory(src) end

    function impl.commit(_, queries) return DB.run(queries) end

    function impl.savedIn()
      return {
        { table = 'players', column = 'inventory', keys = { 'citizenid' }, meta = 'info' },
        { table = 'inventories', column = 'items', keys = { 'identifier' }, meta = 'info' },
      }
    end

    function impl.moved()
      for _, row in ipairs(DB.rows('inventories', { 'identifier', 'items' }, 'items', ('%%"%s"%%'):format(ITEM))) do
        local ok, items = pcall(json.decode, row.items)
        if ok and type(items) == 'table' then
          local waited = 0
          while not inv:GetInventory(row.identifier) and waited < LOAD_WAIT do
            Wait(LOAD_STEP)
            waited = waited + LOAD_STEP
          end
          if inv:GetInventory(row.identifier) then
            inv:SetInventory(row.identifier, items, RES)
          else
            print(("^3[%s] qb-inventory did not load '%s'; restart the whole server before anyone opens it^0"):format(RES, row.identifier))
          end
        end
      end
    end

    return impl
  end,

  client = function()
    local core = exports['qb-core']:GetCoreObject()
    return {
      items = function() return core.Functions.GetPlayerData().items end,
      give = function(id, slot, n)
        local item = core.Functions.GetPlayerData().items[slot]
        if not item then return false end
        local answer = promise.new()
        core.Functions.TriggerCallback('qb-inventory:server:giveItem', function(ok) answer:resolve(ok == true) end, id, item.name, n, slot, item.info)
        return Citizen.Await(answer)
      end,
    }
  end,
})
