local RES = GetCurrentResourceName()
local PORTRAITS, PORTRAIT_WAIT = 'char_creator_portraits', 3000
local INFO_WAIT = 1000

Creator = { open = false }

local session, pending, applying

local function apply(head)
  pending = head
  if applying then return end
  applying = true
  CreateThread(function()
    while pending do
      local clean = Look.clean(pending)
      pending = nil
      if clean and session and Ped.gender(PlayerPedId()) then Ped.setHead(PlayerPedId(), clean) end
    end
    applying = false
  end)
end

local function portraits()
  RequestStreamedTextureDict(PORTRAITS, false)
  local stop = GetGameTimer() + PORTRAIT_WAIT
  while not HasStreamedTextureDictLoaded(PORTRAITS) and GetGameTimer() < stop do Wait(0) end
  return HasStreamedTextureDictLoaded(PORTRAITS)
end

local function stepsOn()
  local out = {}
  for _, k in ipairs({ 'parents', 'face', 'hair', 'details' }) do
    if Config.CreatorOptions.steps[k] ~= false then out[#out + 1] = k end
  end
  return out
end

local function become(model, head)
  local s = session
  local p = Peds.become(model, head)
  if session == s and not s.closing then FreezeEntityPosition(p, true) end
end

function Creator.start(opts)
  if Creator.open or (Menu and Menu.isOpen()) then return false end
  local p = PlayerPedId()
  local g = Ped.gender(p)
  if not g then return false end
  local start = Ped.getHead(p)
  if not start then return false end
  start.tattoos = opts.tattoos
  if opts.tattoos then Ped.knowTattoos(p, opts.tattoos) end
  Creator.open = true
  Hair.pause(true)
  local o, fresh = Config.CreatorOptions, not opts.exit and not opts.shop
  session = { start = start, onSave = opts.onSave, onClose = opts.onClose, exit = opts.exit == true, onDraft = opts.onDraft,
    bucket = fresh and o.bucket, radar = o.hideRadar and not IsRadarHidden(), safe = o.invincible and not GetPlayerInvincible(PlayerId()),
    peds = opts.peds ~= nil, pedStart = opts.ped or false, pedNow = opts.ped or false }
  local mine = session
  if session.radar then DisplayRadar(false) end
  if session.safe then SetPlayerInvincible(PlayerId(), true) end
  if opts.shop then opts.shop.from = start end
  local draft = opts.draft
  if draft then Ped.setHead(p, draft.head) end
  local pictures = portraits()
  if session ~= mine then return false end
  Bridge.ui.clearPrompt()
  Bridge.ui.screen(true)
  SetNuiFocus(true, true)
  Camera.on(false)
  Camera.preset('face', 0.71)
  FreezeEntityPosition(p, true)
  ClearPedTasks(p)
  SendNUIMessage({ action = 'creator', head = draft and draft.head or start, step = draft and draft.step or nil, choices = Ped.headChoices(p), gender = g, split = opts.split == true, exit = session.exit, shop = opts.shop, drafts = opts.onDraft ~= nil,
    name = opts.name or '', portraits = pictures, pictures = Config.Pictures, texts = Texts, lang = Config.Locale, steps = fresh and stepsOn() or nil, peds = opts.peds, ped = opts.ped or '' })
  if session.bucket then Bridge.ui.call('lookBucket', true) end
  if opts.ped and session == mine then become(opts.ped) end
  return true
end

local function finish()
  local s = session
  session, pending = nil, nil
  Creator.open = false
  SetNuiFocus(false, false)
  Bridge.ui.screen(false)
  SendNUIMessage({ action = 'creatorClose' })
  FreezeEntityPosition(PlayerPedId(), false)
  Camera.off()
  SetStreamedTextureDictAsNoLongerNeeded(PORTRAITS)
  Hair.pause(false)
  if s.radar then DisplayRadar(true) end
  if s.safe then SetPlayerInvincible(PlayerId(), false) end
  return s
end

RegisterNUICallback('creatorLook', function(d, cb)
  cb({})
  if session and not session.closing and type(d) == 'table' and type(d.head) == 'table' then apply(d.head) end
end)

RegisterNUICallback('creatorDraft', function(d, cb)
  cb({})
  if session and session.onDraft and type(d) == 'table' and type(d.head) == 'table' then session.onDraft(d.head, d.step) end
end)

RegisterNUICallback('creatorPed', function(d, cb)
  cb({})
  if not session or session.closing or not session.peds or type(d) ~= 'table' then return end
  local model = d.model ~= '' and d.model or false
  if model and not Peds.known(model) then return end
  session.pedNow = model
  become(model, not model and Look.clean(d.head) or nil)
end)

RegisterNUICallback('creatorSave', function(d, cb)
  local s = session
  if not s or s.closing then cb({ ok = false, why = 'done' }) return end
  if s.pedNow then
    local ok, why = Bridge.ui.call('pedSet', s.pedNow)
    cb({ ok = ok == true, why = ok ~= true and why or nil })
    if ok ~= true or session ~= s then return end
    finish()
    if s.onClose then s.onClose(true) end
    return
  end
  if s.pedStart then
    local ok, why = Bridge.ui.call('pedSet', false)
    if ok ~= true then cb({ ok = false, why = why or 'failed' }) return end
    s.pedStart = false
  end
  local head = Look.clean(type(d) == 'table' and d.head)
  if not head then cb({ ok = false, why = 'failed' }) return end
  local p = PlayerPedId()
  Ped.setHead(p, head)
  local worn = Ped.getHead(p)
  if worn then head.hair.style = worn.hair.style end
  local ok, why = s.onSave(head, type(d.pay) == 'string' and d.pay or nil)
  cb({ ok = ok == true, why = ok ~= true and why or nil })
  if ok ~= true or session ~= s then return end
  finish()
  if s.onClose then s.onClose(true) end
end)

RegisterNUICallback('creatorExit', function(_, cb)
  cb({})
  local s = session
  if not s or s.closing or not s.exit then return end
  s.closing, pending = true, nil
  while applying do Wait(0) end
  if s.pedStart then Peds.become(s.pedStart)
  elseif s.pedNow then Peds.become(false, s.start)
  else Ped.setHead(PlayerPedId(), s.start) end
  if session ~= s then return end
  finish()
  if s.onClose then s.onClose(false) end
end)

function Creator.info()
  local info = Bridge.ui.call('lookGet')
  if type(info) ~= 'table' then
    Wait(INFO_WAIT)
    info = Bridge.ui.call('lookGet')
  end
  return type(info) == 'table' and info or {}
end

function Creator.edit(cancel, onClose, extra, info)
  info = info or Creator.info()
  local exit = cancel or not info.create
  return Creator.start({
    split = Bridge.names.framework ~= 'whip', exit = exit, name = info.name or '',
    draft = not exit and type(info.draft) == 'table' and info.draft or nil,
    onDraft = not exit and function(head, step) Bridge.ui.call('lookDraft', head, step) end or nil,
    onSave = function(head) return Bridge.ui.call('lookSave', head) end,
    onClose = onClose,
    peds = extra and extra.peds, ped = extra and extra.ped,
  })
end

AddEventHandler('onResourceStop', function(r)
  if r ~= RES or not session then return end
  local s = finish()
  Ped.setHead(PlayerPedId(), s.start, false, true)
end)

Bridge.onReady(function()
  Bridge.framework.onUnloaded(function()
    if session then finish() end
  end)
end)
