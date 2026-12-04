local RES = GetCurrentResourceName()
local KINDS = { 'barber', 'surgeon', 'tattoo' }
local ZONE = {}
for _, z in ipairs(Look.ZONES) do ZONE[z] = true end

Shops = {}

local function services(kind, prices)
  local out = {}
  for i, s in ipairs(Look.SHOPS[kind]) do
    out[i] = { key = s.key, price = prices[s.key] or 0, hair = s.hair, overlays = s.overlays, features = s.features, eyes = s.eyes }
  end
  return out
end

local catalogue

local function tattoos(g, prices)
  if not catalogue then
    local ok, d = pcall(json.decode, LoadResourceFile(RES, 'data/tattoos.json') or '')
    catalogue = ok and type(d) == 'table' and type(d.tattoos) == 'table' and d.tattoos or {}
  end
  local out = {}
  for _, t in ipairs(catalogue) do
    if t.type == 'tattoo' and type(t.label) == 'string' and (t.gender == '' or t.gender == g) and ZONE[t.zone] and not t.name:lower():find('_hair_', 1, true) then
      local label = GetLabelText(t.label)
      out[#out + 1] = { c = t.collection, n = t.name, z = t.zone, l = label and label ~= 'NULL' and label or t.name, p = math.floor((tonumber(t.cost) or 0) * prices.percent / 100 + 0.5) }
    end
  end
  return out
end

function Shops.open(kind)
  if Creator.open or Menu.isOpen() then return false end
  local info, why = Bridge.ui.call('shopOpen', kind)
  if type(info) ~= 'table' then
    Bridge.ui.notify('error', why == 'far' and 'shop_far' or 'failed')
    return false
  end
  local shop = { kind = kind, pay = info.pay }
  if kind == 'tattoo' then
    shop.catalogue, shop.remove, shop.max = tattoos(Ped.gender(PlayerPedId()), info.prices), info.prices.remove, info.max
  else
    shop.services = services(kind, info.prices)
  end
  return Creator.start({
    exit = true,
    draft = info.draft or nil,
    tattoos = info.tattoos,
    shop = shop,
    onDraft = function(head, step) Bridge.ui.call('shopDraft', kind, head, step) end,
    onSave = function(head, account)
      local ok, res = Bridge.ui.call('shopPay', kind, head, account)
      if ok == true and type(res) == 'number' and res > 0 then Bridge.ui.notify('success', 'shop_paid', res) end
      return ok, res
    end,
    onClose = function(paid)
      if not paid then Bridge.ui.call('shopDraft', kind, false) end
    end,
  })
end

local function canOpen()
  return Menu.ready and not Menu.isOpen() and not Creator.open and not IsPedInAnyVehicle(PlayerPedId(), false)
end

Bridge.onReady(function()
  for _, kind in ipairs(KINDS) do
    local spots = {}
    local function build()
      for _, spot in ipairs(spots) do spot.remove() end
      spots = {}
      local blips, base = {}, Config.Shops[kind].blip
      for i, s in ipairs(Live.shops(kind)) do
        local label = s.label or L(kind)
        spots[i] = Bridge.ui.spot({ id = kind .. i, coords = s.coords, radius = s.radius, label = label, canUse = canOpen, onUse = function() Shops.open(kind) end })
        local look = s.blip == nil and base or s.blip
        if look then blips[#blips + 1] = { coords = s.coords, label = label, look = look } end
      end
      Bridge.ui.blips(blips, kind)
    end
    build()
    Live.onChange(kind, build)
  end
end)
