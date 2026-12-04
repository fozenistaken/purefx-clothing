local RES = GetCurrentResourceName()
local ITEM = RES .. '_piece'
local POCKETS = { player = true, accessory = true }
local READY_EVERY, READY_TRIES = 500, 240
local BLUR_FADE = 250
local HOTBAR = 5
local SAVED = {
  { 'character_inventory', { 'charId', 'container', 'slot' } },
  { 'container_inventory', { 'containerId', 'slot' } },
  { 'vehicle_inventory', { 'vehicleId', 'storageType', 'slot' } },
  { 'ground_items', { 'id' } },
  { 'pending_gives', { 'id' } },
}

Bridge.define('inventory', 'whip', {
  version = 'whip_core 1.6.0',

  server = function()
    local impl = { sealed = true }

    Whip.register(function()
      Whip.core:RegisterItem(ITEM, {
        name = L('item_name'), weight = Config.ItemWeight / 1000, type = 'clothing', stack = false, usable = true,
        metaFields = { { key = 'label', label = L('item_name') }, { key = 'description', label = L('item_about') } },
      })
    end)

    local function addressOf(src, slot)
      local pocket, n = tostring(slot):match('^(%l+):(%d+)$')
      n = math.tointeger(tonumber(n))
      return POCKETS[pocket] and n and n > 0 and { kind = 'player', id = src, sub = pocket, slot = n } or nil
    end

    local function textOf(addr) return ('%s:%d'):format(addr.sub, addr.slot) end

    local function pieceOf(x)
      if x and x.item == ITEM and type(x.metadata) == 'table' and type(x.metadata.uid) == 'string' then return x.metadata end
    end

    function impl.ready()
      for _ = 1, READY_TRIES do
        if Whip.core:GetItemDef(ITEM) then return true end
        Wait(READY_EVERY)
      end
      return false, ("whip_core did not take the item '%s', see its console"):format(ITEM)
    end

    local function pastHotbar(src)
      local ok, pocket = pcall(Whip.core.StoreRead, Whip.core, { kind = 'player', id = src, sub = 'player' })
      if not ok or type(pocket) ~= 'table' or type(pocket.items) ~= 'table' then return nil end
      local items = pocket.items
      for slot = HOTBAR + 1, tonumber(pocket.slots) or 0 do
        if items[slot] == nil and items[tostring(slot)] == nil then return slot end
      end
    end

    function impl.add(src, piece)
      local slot = pastHotbar(src)
      if slot and Whip.core:StoreGive({ kind = 'player', id = src, sub = 'player', slot = slot }, ITEM, 1, piece, RES) then
        return true
      end
      return Whip.core:AddItem(src, ITEM, 1, piece, { noDrop = true, reason = RES }) == 'inventory'
    end

    function impl.get(src, slot)
      local addr = addressOf(src, slot)
      return addr and pieceOf(Whip.core:GetItemAt(addr)) or nil
    end

    function impl.take(src, slot, uid)
      local addr = addressOf(src, slot)
      local taken = addr and Whip.core:StoreTake(addr, 1, { item = ITEM, metadata = { uid = uid }, reason = RES })
      return taken and pieceOf(taken) or nil
    end

    function impl.list(src)
      local found, why = Whip.core:FindAllItems(src, ITEM)
      if not found or why then return nil end
      local out = {}
      for _, x in ipairs(found) do
        local piece = pieceOf(x)
        if piece then out[#out + 1] = { slot = textOf(x.addr), piece = piece } end
      end
      return out
    end

    function impl.canCarry(src, pieces)
      return #pieces == 0 or Whip.core:CanFitItem(src, ITEM, #pieces) == true
    end

    function impl.onUse(fn)
      Whip.register(function()
        Whip.core:RegisterUseHandler(ITEM, function(src, _, _, addr)
          fn(src, textOf(addr))
          return false
        end)
      end)
    end

    function impl.commit(src, queries) return Whip.core:CommitWithAction(queries, { source = src }) == true end

    function impl.savedIn()
      local out = {}
      for i, t in ipairs(SAVED) do out[i] = { table = t[1], column = 'metadata', keys = t[2], deep = true, like = '%"coll"%' } end
      return out
    end

    function impl.moved() return 'restart' end

    return impl
  end,

  client = function()
    AddEventHandler('whip_core:ui:stateChanged', function(e)
      if type(e) ~= 'table' or not e.open or GetConvar('whip_inventory_renderer', '') ~= RES then return end
      if not Whip.core:IsInventoryOpen() then return end
      TriggerScreenblurFadeOut(0)
      Wait(BLUR_FADE)
      if Whip.core:IsInventoryOpen() then TriggerScreenblurFadeOut(0) end
    end)
    return {}
  end,
})
