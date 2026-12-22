Match = { state = { shirt = 'auto', shirtTex = 0, arm = 'auto', glove = nil } }

local state = Match.state

function Match.copy()
  local out = {}
  for k, v in pairs(state) do out[k] = v end
  return out
end

local function fill(from)
  state.shirt, state.shirtTex, state.arm, state.glove = from.shirt, from.shirtTex, from.arm, from.glove
end

function Match.with(other, fn)
  local mine = Match.copy()
  fill(other)
  fn()
  fill(mine)
end

function Match.isGlove(p, coll, li)
  local g = Ped.gender(p)
  return g ~= nil and li ~= nil and li >= 0 and Pieces.gloves(g).set[Pieces.key(coll, li)] == true
end

local KINDS = { tee = { 't', 'ta' }, bu = { 'b', 'ba' }, crop = { 'c', 'ca' } }

local function putShirt(p, g, e, choice, info)
  local kind = state.shirt
  if kind == 'auto' then kind = choice.shirt or (e and e.o ~= 1 and 'tee') or 'none' end
  local field = KINDS[kind]
  local sh = field and e and e.s and e.s[field[1]]
  if sh then
    Ped.setComp(p, 8, Ped.realColl(p, sh[1]), sh[2], state.shirtTex)
    info.shirt = kind
    return e[field[2]] or (kind == 'tee' and { '', 8 }) or nil
  end
  Ped.setComp(p, 8, '', Config.NoUndershirt[g], 0)
  info.shirt = 'none'
end

local function putArm(p, g, arm)
  local hl = Pieces.handless(g)
  local glove = state.glove
  local swap = glove ~= nil and not Pieces.gloves(g).keeps[Pieces.key(glove[1], glove[2])]
  if state.arm == 'auto' and arm then
    local h = swap and hl.to[Pieces.key(arm[1], arm[2])] or arm
    Ped.setComp(p, 3, Ped.realColl(p, h[1]), h[2], 0)
    return
  end
  local coll, li = Ped.getComp(p, 3)
  local k = Pieces.key(coll, li)
  local other = swap and hl.to[k] or (not swap and hl.from[k])
  if other then Ped.setComp(p, 3, Ped.realColl(p, other[1]), other[2], 0) end
end

function Match.auto(p)
  local g = Ped.gender(p)
  if not g then return {} end
  local coll, li = Ped.getComp(p, 11)
  local e = Pieces.match(g).tops[Pieces.key(coll, li)]
  local choice = Pieces.topChoice(g, coll, li)
  local s = e and e.s
  local info = { hasShirt = s ~= nil, known = e ~= nil, hasTee = s ~= nil and s.t ~= nil, hasBu = s ~= nil and s.b ~= nil, hasCrop = s ~= nil and s.c ~= nil, optional = e ~= nil and e.o == 1 }
  local bare = coll == '' and li == (Config.Off[g] or {})[11]
  local arm = bare and { '', Config.BareArms[g] } or (e and e.a)
  local sc, sl = Ped.getComp(p, 8)
  info.gear = Pieces.gear(g).set[Pieces.key(sc, sl)] ~= nil
  if info.gear then
    info.shirt = 'gear'
  elseif state.shirt ~= 'manual' then
    arm = putShirt(p, g, e, choice, info) or arm
  end
  if choice.arm and not bare then arm = choice.arm end
  info.unfitted = not bare and e == nil and choice.arm == nil
  putArm(p, g, arm or { '', Config.BareArms[g] })
  return info
end

local function shirtKind(e, coll, li)
  for kind, fields in pairs(KINDS) do
    local sh = e and e.s and e.s[fields[1]]
    if sh and Pieces.key(sh[1], sh[2]) == Pieces.key(coll, li) then return kind end
  end
end

function Match.uniform(p, look)
  local g = Ped.gender(p)
  if not g then return end
  local tc, tl = Ped.getComp(p, 11)
  local ac, al = Ped.getComp(p, 3)
  local sc, sl, stex = Ped.getComp(p, 8)
  local gc, gl, gtex = Ped.getComp(p, 10)
  local function open(part, coll, li) return (look['11'] and not look[part]) or Pieces.emptied(g, part, coll, li) end
  state.glove = Match.isGlove(p, gc, gl) and { gc, gl, gtex } or nil
  state.shirt = open('8', sc, sl) and 'auto' or shirtKind(Pieces.match(g).tops[Pieces.key(tc, tl)], sc, sl) or 'manual'
  state.shirtTex = stex
  state.arm = open('3', ac, al) and 'auto' or 'manual'
  Match.auto(p)
  state.shirt, state.arm = 'manual', 'manual'
end
