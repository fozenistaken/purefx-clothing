local KINDS = { 'barber', 'surgeon', 'tattoo' }
local ICONS = { barber = 'scissors', surgeon = 'user-doctor', tattoo = 'pen-nib' }
local DRAFT_WAIT = 600
local ZONE = {}
for _, z in ipairs(Look.ZONES) do ZONE[z] = true end

Shops = {}

local function services(kind, prices)
  local out = {}
  for i, s in ipairs(Look.SHOPS[kind]) do
    out[i] = { key = s.key, price = prices[s.key] or 0, hair = s.hair, overlays = s.overlays, features = s.features, eyes = s.eyes, fade = s.fade }
  end
  return out
end

local function tattoos(g, prices)
  local out = {}
  for _, t in ipairs(Ped.catalogue()) do
    if t.type == 'tattoo' and type(t.label) == 'string' and (t.gender == '' or t.gender == g) and ZONE[t.zone] and not Look.isFade(t) then
      local label = GetLabelText(t.label)
      out[#out + 1] = { c = t.collection, n = t.name, z = t.zone, l = label and label ~= 'NULL' and label or t.name, p = math.floor((tonumber(t.cost) or 0) * prices.percent / 100 + 0.5) }
    end
  end
  return out
end

function Shops.open(kind)
  if Menu.taken() then return false end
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
      if paid then return end
      local ok, why = Bridge.ui.call('shopDraft', kind, false)
      if ok or why ~= 'busy' then return end
      Wait(DRAFT_WAIT)
      Bridge.ui.call('shopDraft', kind, false)
    end,
  })
end

local function canOpen()
  return Menu.ready and not Menu.taken() and not IsPedInAnyVehicle(PlayerPedId(), false)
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
        spots[i] = Bridge.ui.spot({ id = kind .. i, coords = s.coords, radius = s.radius, label = label, icon = ICONS[kind], canUse = canOpen, onUse = function() Shops.open(kind) end })
        local look = s.blip == nil and base or s.blip
        if look then blips[#blips + 1] = { coords = s.coords, label = label, look = look } end
      end
      Bridge.ui.blips(blips, kind)
    end
    build()
    Live.onChange(kind, build)
  end
end)
