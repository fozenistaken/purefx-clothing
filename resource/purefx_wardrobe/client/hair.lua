Hair = { on = false }

local real, paused = nil, false

local function hiddenStyle(p, g, coll, li)
  local def = Config.HairHide[g]
  if not def then return nil end
  local to = def.styles[('%s:%d'):format(coll:lower(), li)] or def.fallback
  local name = Ped.realColl(p, to[1])
  if to[2] >= GetNumberOfPedCollectionDrawableVariations(p, 2, name) then return nil end
  return name, to[2]
end

local function hide()
  local p = PlayerPedId()
  local g = Ped.gender(p)
  if not g then return end
  local coll, li, tex = Ped.getComp(p, 2)
  local name, to = hiddenStyle(p, g, coll, li)
  if not name or (name:lower() == coll:lower() and to == li) then return end
  real = { coll = coll, li = li, tex = tex, style = GetPedDrawableVariation(p, 2) }
  Ped.setComp(p, 2, name, to, 0)
end

local function show()
  if not real then return end
  local p, r = PlayerPedId(), real
  real = nil
  Ped.setComp(p, 2, Ped.realColl(p, r.coll), r.li, r.tex)
end

function Hair.real() return real end

function Hair.set(on)
  Hair.on = on == true
  if Hair.on and not paused then
    if not real then hide() end
  else
    show()
  end
end

function Hair.pause(yes)
  paused = yes == true
  if paused then show() elseif Hair.on and not real then hide() end
end

local function reapply()
  real = nil
  if Hair.on and not paused then hide() end
end

RegisterNUICallback('hairHide', function(d, cb)
  Hair.set(type(d) == 'table' and d.on == true)
  cb({ on = Hair.on })
end)

Bridge.onReady(function()
  Bridge.creator.onApplied(reapply)
  Bridge.ui.onPedChanged(reapply)
end)
