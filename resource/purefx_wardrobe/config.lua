Config = {}

-- language of every text: a file name in locales\ without .json. Example: 'en' or 'tr'
Config.Locale = 'en'

-- which framework, inventory and character creator to use. 'auto' takes the first one that is running.
-- Framework: 'auto', 'qbox', 'qbcore', 'esx', 'ox_core', 'whip'. Example: 'auto'
Config.Framework = 'auto'

-- Inventory: 'auto', 'ox_inventory', 'qb-inventory', 'whip'. Example: 'auto'
Config.Inventory = 'auto'

-- Creator: 'auto', 'purefx' (this script's own), 'illenium-appearance', 'fivem-appearance', 'qb-clothing', 'esx_skin', 'whip', 'none'.
-- 'auto' never picks 'purefx'; name it to use it. Example: 'purefx'
Config.Creator = 'auto'

-- /pedmenu [server id]: the appearance menu staff open for a player: face, hair, details and a ped model (any game ped,
-- or back to the player's own character). Clothing is off while someone is a ped. aliases = other names for it.
-- minutes = how long an opened menu may save, 1-240. allow = who may also open it for themselves (staff always can):
-- jobs = job names, aces = ACE permissions, citizens = character ids; empty = staff only.
-- Example: { command = 'pedmenu', aliases = { 'charface' }, minutes = 30, allow = { jobs = {}, aces = { 'purefx.peds' }, citizens = {} } }
Config.PedMenu = { command = 'pedmenu', aliases = { 'charface' }, minutes = 30, allow = { jobs = {}, aces = {}, citizens = {} } }

-- PureFX's own character creator. steps = the steps a new character goes through (false hides one; the check at the end
-- always shows). bucket = a new character is made in a routing bucket of its own, number bucketFrom + server id
-- (pick a range no other script uses, e.g. 50000-59999). invincible = no damage while the creator or a shop is open.
-- hideRadar = the minimap is hidden while it is open.
-- Example: { steps = { parents = true, face = true, hair = true, details = true }, bucket = true, bucketFrom = 50000, invincible = true, hideRadar = true }
Config.CreatorOptions = {
  steps = { parents = true, face = true, hair = true, details = true },
  bucket = true,
  bucketFrom = 50000,
  invincible = true,
  hideRadar = true,
}

-- clothes as inventory items: true = always, false = never (clothes are kept in this script's own list),
-- 'auto' = when a supported inventory is running. Example: 'auto'
Config.Items = 'auto'

-- item name in ox_inventory and qb-inventory: lower case, no spaces. WHIP names its item after the resource.
-- Example: 'clothing'
Config.ItemName = 'clothing'

-- items off: most pieces one character may own, 1-1000. Example: 200
Config.MaxOwned = 200

-- item pictures from html\pics (written by the PureFX app). Without them the menu shows numbers. Example: true
Config.Pictures = true

-- name of the filter for clothes that are not Rockstar's; false takes the text of the locale file. Example: 'My server'
Config.CustomLabel = false

-- how collection names are shown: a Lua pattern and the text for it (%s = what the pattern's brackets caught).
-- Example: { { '^myclothes_[mf](%d+)$', 'My clothes %s' } }
Config.PackLabels = {}

-- what an empty worn slot puts on, per ped model and component: Rockstar's bare or empty drawables. Components not
-- listed stay as they are. Example: m = { [4] = 61 } (no trousers)
Config.Off = {
  m = { [1] = 0, [4] = 61, [5] = 0, [6] = 34, [7] = 0, [9] = 0, [10] = 0, [11] = 15 },
  f = { [1] = 0, [4] = 15, [5] = 0, [6] = 35, [7] = 0, [9] = 0, [10] = 0, [11] = 15 },
}

-- the "no undershirt" drawable of the base game (component 8), per ped model. Example: { m = 15, f = 14 }
Config.NoUndershirt = { m = 15, f = 14 }

-- the arms (component 3) with the bare torso skin, put on with the empty top, per ped model. Example: { m = 15, f = 15 }
Config.BareArms = { m = 15, f = 15 }

-- menu categories in order. comp = component id or prop = prop anchor; prefix = start of the picture file names;
-- cam = a name from Config.Cameras. Arms (3) and undershirts (8) are not listed: the menu picks them for the top.
-- locker = true: only in a changing room. gear = true: gear worn in the undershirt slot. gloves = true: the glove list.
-- keep = true: clicking the worn piece again leaves it on. label = own text instead of the locale's cat_<key>.
Config.Categories = {
  { key = 'tops',      comp = 11, prefix = 'jbib',     cam = 'torso', keep = true },
  { key = 'gear',      comp = 8,  prefix = 'accs',     cam = 'torso', locker = true, gear = true },
  { key = 'gloves',    comp = 10, prefix = 'decl',     cam = 'hands', gloves = true },
  { key = 'legs',      comp = 4,  prefix = 'lowr',     cam = 'legs',  keep = true },
  { key = 'shoes',     comp = 6,  prefix = 'feet',     cam = 'feet',  keep = true },
  { key = 'vests',     comp = 9,  prefix = 'task',     cam = 'torso' },
  { key = 'bags',      comp = 5,  prefix = 'hand',     cam = 'torso' },
  { key = 'chains',    comp = 7,  prefix = 'teef',     cam = 'torso' },
  { key = 'decals',    comp = 10, prefix = 'decl',     cam = 'torso' },
  { key = 'masks',     comp = 1,  prefix = 'berd',     cam = 'face' },
  { key = 'hats',      prop = 0,  prefix = 'p_head',   cam = 'face' },
  { key = 'glasses',   prop = 1,  prefix = 'p_eyes',   cam = 'face' },
  { key = 'ears',      prop = 2,  prefix = 'p_ears',   cam = 'face' },
  { key = 'watches',   prop = 6,  prefix = 'p_lwrist', cam = 'hands' },
  { key = 'bracelets', prop = 7,  prefix = 'p_rwrist', cam = 'hands' },
}

-- worn slots in order. key = the slot's name, cats = the menu categories that go there, comp or prop = what it sets on
-- the ped. label = own text instead of the locale's slot_<key>. Example: { key = 'hat', prop = 0, cats = { 'hats' } }
Config.WornSlots = {
  { key = 'hat',      prop = 0,  cats = { 'hats' } },
  { key = 'glasses',  prop = 1,  cats = { 'glasses' } },
  { key = 'ears',     prop = 2,  cats = { 'ears' } },
  { key = 'mask',     comp = 1,  cats = { 'masks' } },
  { key = 'chain',    comp = 7,  cats = { 'chains' } },
  { key = 'bag',      comp = 5,  cats = { 'bags' } },
  { key = 'watch',    prop = 6,  cats = { 'watches' } },
  { key = 'bracelet', prop = 7,  cats = { 'bracelets' } },
  { key = 'top',      comp = 11, cats = { 'tops' } },
  { key = 'vest',     comp = 9,  cats = { 'vests' } },
  { key = 'gloves',   comp = 10, cats = { 'gloves' } },
  { key = 'decal',    comp = 10, cats = { 'decals' } },
  { key = 'pants',    comp = 4,  cats = { 'legs' } },
  { key = 'shoes',    comp = 6,  cats = { 'shoes' } },
}

-- the game's own animation when a piece goes on or off, per worn slot; without off, on plays for both. dict and clip =
-- an animation of the game; time = how long it plays in ms, 300-5000; at = when the piece changes, 1 to time; walk =
-- true: the player can keep walking. Config.Motions = false turns all of them off.
-- Example: hat = { on = { dict = 'mp_masks@on_foot', clip = 'put_on_mask', time = 900, at = 600, walk = true } }
Config.Motions = {
  hat = {
    on = { dict = 'mp_masks@on_foot', clip = 'put_on_mask', time = 900, at = 600, walk = true },
    off = { dict = 'missheist_agency2ahelmet', clip = 'take_off_helmet_stand', time = 1400, at = 900, walk = true },
  },
  glasses = { on = { dict = 'clothingspecs', clip = 'take_off', time = 1400, at = 900, walk = true } },
  ears = { on = { dict = 'mp_cp_stolen_tut', clip = 'b_think', time = 900, at = 600, walk = true } },
  mask = {
    on = { dict = 'mp_masks@on_foot', clip = 'put_on_mask', time = 900, at = 600, walk = true },
    off = { dict = 'missfbi4', clip = 'takeoff_mask', time = 1600, at = 800, walk = true },
  },
  chain = { on = { dict = 'clothingtie', clip = 'try_tie_positive_a', time = 2100, at = 1200, walk = true } },
  bag = {
    on = { dict = 'oddjobs@basejump@ig_15', clip = 'puton_parachute', time = 3000, at = 1400, walk = true },
    off = { dict = 'anim@heists@ornate_bank@grab_cash', clip = 'intro', time = 1600, at = 900, walk = true },
  },
  watch = { on = { dict = 'nmt_3_rcm-10', clip = 'cs_nigel_dual-10', time = 1200, at = 800, walk = true } },
  bracelet = { on = { dict = 'nmt_3_rcm-10', clip = 'cs_nigel_dual-10', time = 1200, at = 800, walk = true } },
  top = { on = { dict = 'missmic4', clip = 'michael_tux_fidget', time = 1500, at = 900, walk = true } },
  vest = { on = { dict = 'clothingtie', clip = 'try_tie_negative_a', time = 1200, at = 800, walk = true } },
  gloves = { on = { dict = 'nmt_3_rcm-10', clip = 'cs_nigel_dual-10', time = 1200, at = 800, walk = true } },
  decal = { on = { dict = 'clothingtie', clip = 'try_tie_negative_a', time = 1200, at = 800, walk = true } },
  pants = { on = { dict = 're@construction', clip = 'out_of_breath', time = 1300, at = 800, walk = true } },
  shoes = { on = { dict = 'random@domestic', clip = 'pickup_low', time = 1200, at = 700 } },
}

-- camera views: dist = metres from the ped, 0.5-4; height = metres above the ped's middle, -1 to 1; pitch = degrees,
-- -40 to 60. Example: face = { dist = 0.9, height = 0.62, pitch = 2.0 }
Config.Cameras = {
  full  = { dist = 2.6, height = 0.0,   pitch = 4.0 },
  face  = { dist = 0.9, height = 0.62,  pitch = 2.0 },
  torso = { dist = 1.6, height = 0.25,  pitch = 4.0 },
  hands = { dist = 1.3, height = 0.0,   pitch = 8.0 },
  legs  = { dist = 1.8, height = -0.45, pitch = 6.0 },
  feet  = { dist = 1.2, height = -0.85, pitch = 14.0 },
}

-- clothing stores. coords = vector3, radius = metres, 1-10. label = own name on the map, or leave it out.
-- Example: { label = 'Binco', coords = vector3(425.91, -801.03, 29.49), radius = 3.0 }
Config.Stores = {
  { coords = vector3(1693.2, 4828.11, 42.07), radius = 3.0 },
  { coords = vector3(-705.5, -149.22, 37.42), radius = 3.0 },
  { coords = vector3(-1192.61, -768.4, 17.32), radius = 3.0 },
  { coords = vector3(425.91, -801.03, 29.49), radius = 3.0 },
  { coords = vector3(-168.73, -301.41, 39.73), radius = 3.0 },
  { coords = vector3(75.39, -1398.28, 29.38), radius = 3.0 },
  { coords = vector3(-827.39, -1075.93, 11.33), radius = 3.0 },
  { coords = vector3(-1445.86, -240.78, 49.82), radius = 3.0 },
  { coords = vector3(9.22, 6515.74, 31.88), radius = 3.0 },
  { coords = vector3(615.35, 2762.72, 42.09), radius = 3.0 },
  { coords = vector3(1191.61, 2710.91, 38.22), radius = 3.0 },
  { coords = vector3(-3171.32, 1043.56, 20.86), radius = 3.0 },
  { coords = vector3(-1105.52, 2707.79, 19.11), radius = 3.0 },
  { coords = vector3(-1119.24, -1440.6, 5.23), radius = 3.0 },
}

-- store map markers. sprite and colour from https://docs.fivem.net/docs/game-references/blips/, scale 0.5-1.0;
-- false = no markers. Example: { sprite = 73, colour = 47, scale = 0.7 }
Config.Blip = { sprite = 73, colour = 47, scale = 0.7 }

-- price of a piece when nothing is set for it or its category ($), 0-10000000. Example: 100
Config.DefaultPrice = 100

-- how players pay, in this order: 'cash' and / or 'bank'. Example: { 'cash', 'bank' }
Config.PayWith = { 'cash', 'bank' }

-- most pieces in one basket, 1-100. Example: 30
Config.MaxBasket = 30

-- a new character picks one free outfit after the creator. enabled = false: no free outfit. required = worn slots
-- that must be filled before the picker closes. Example: { enabled = true, required = { 'top', 'pants', 'shoes' } }
Config.Starter = { enabled = true, required = { 'top', 'pants', 'shoes' } }

-- who may change prices, open the free menu and use the admin calls: the name of an ACE permission (WHIP uses its own
-- permission, purefx_wardrobe_admin). Give it in server.cfg with: add_ace group.admin purefx.admin allow. Example: 'purefx.admin'
Config.AdminAce = 'purefx.admin'

-- the admins' free clothing menu. command = its name; minutes = how long the player it was opened for may take pieces,
-- 1-240; resolve = a resource and export that turns the typed number into a server id, or false for server ids.
-- Example: { command = 'clothingmenu', minutes = 30, resolve = { resource = 'my_ids', export = 'Resolve' } }
Config.AdminMenu = { command = 'clothingmenu', minutes = 30, resolve = false }

-- the player's own clothing screen. command = its name; key = default key or '' for none; onUse = open it after a
-- clothing item was used. Example: { command = 'clothes', key = 'F6', onUse = false }
Config.Screen = { command = 'clothes', key = '', onUse = false }

-- how near someone must be to be given something from the inventory, in metres (1 to 10). Example: 3.0
Config.GiveRange = 3.0

-- what the give list shows of the people near you: 'id' = the server id, 'name' = the name of the character. Other
-- scripts can still show the names of people who know each other (docs\api.md, registerKnown). Example: 'id'
Config.GiveShows = 'id'

-- which jobs may wear which job pieces: group (as marked in the PureFX app: police, fire, ems, other) = job names.
-- Example: police = { 'police', 'sheriff' }
Config.JobGroups = {
  police = { 'police' },
  fire = { 'fire' },
  ems = { 'ambulance' },
  other = {},
}

-- changing rooms. job = job name; minGrade = lowest grade, 0 and up; onDutyOnly = only on duty; coords, radius in metres.
-- Example: { job = 'police', minGrade = 0, onDutyOnly = false, coords = vector3(454.91, -990.89, 30.69), radius = 2.0 }
Config.Rooms = {}

-- barbers and plastic surgeons. prices = price per service when a place sets none ($, 0-10000000); each place can set
-- its own in the admin panel. blip = map marker (sprite, colour 0-85, scale 0.3-2.0) or false. places = { coords,
-- radius 1-10, label }; add them here or in game with the admin panel.
-- Example place: { label = 'Downtown', coords = vector3(100.0, -200.0, 30.0), radius = 3.0 }
Config.Shops = {
  barber = {
    prices = { hair = 40, hairColour = 30, fade = 20, eyebrows = 15, beard = 20, chestHair = 15, makeup = 25 },
    blip = { sprite = 71, colour = 0, scale = 0.7 },
    places = {},
  },
  surgeon = {
    prices = { nose = 500, eyebrows = 300, cheeks = 400, eyes_mouth = 400, jaw = 500, chin = 400, neck = 300 },
    blip = { sprite = 61, colour = 0, scale = 0.7 },
    places = {},
  },
  -- tattoo prices: percent = share of the game's own shop price (data/tattoos.json, made by Export), 0-1000;
  -- remove = price to remove one. max = most tattoos one character wears, 1-200: other players may not see them all
  -- past the game's sync limit, which is not known; lower it if tattoos go missing for others. Example: max = 50
  tattoo = {
    prices = { percent = 10, remove = 250 },
    max = 50,
    blip = { sprite = 75, colour = 0, scale = 0.7 },
    places = {},
  },
}

-- how players open stores, shops and changing rooms (not on WHIP, which uses its own prompts): 'auto' = an ox_target or
-- qb-target zone when one of them runs, else the E key; 'key' = always the E key. Example: 'auto'
Config.Interact = 'auto'

-- with the E key: also show the place in the radial menu (ox_lib, or qb-radialmenu) while the player is in it.
-- Example: false
Config.Radial = false

-- with Config.Creator = 'purefx': answer other scripts that call illenium-appearance, fivem-appearance, qb-clothing,
-- skinchanger or esx_skin (exports and events) while that resource is not running. true or false. Example: true
Config.Compat = true

-- the Hide hair button of the inventory and the clothing screen: the hair style shown while hair is hidden, per body
-- (m, f). fallback = { collection or '' for the base game, number }; styles = an own short version of single styles,
-- 'collection:number' = { collection, number }. Saved looks always keep the real hair.
-- Example: m = { fallback = { '', 1 }, styles = { [':15'] = { '', 43 } } }
Config.HairHide = {
  m = { fallback = { '', 1 }, styles = {} },
  f = { fallback = { 'mp_f_gunrunning_hair_01', 24 }, styles = {} },
}

-- ready uniforms per job, offered in its changing rooms. pieces: worn slot (or 'undershirt', 'arms') =
-- { collection or '' for the base game, number, colour }; model 'm' or 'f'.
-- Example: police = { { name = 'Patrol', model = 'm', pieces = { top = { '', 55, 0 }, pants = { '', 25, 0 } } } }
Config.RoomPresets = {}

-- job bosses (QBCore, Qbox, ESX) keep uniforms for their changing rooms: from the qb-management or qbx_management boss
-- menu, or this command. Not on WHIP, which manages jobs itself. Example: { command = 'bossuniforms' }
Config.BossUniforms = { command = 'bossuniforms' }

-- players' own outfits (illenium's player_outfits table): max per character, 1-100; command = opens the outfit list.
-- Outfits put on the clothing items the player owns; with clothing items off they work as in illenium.
-- Example: { max = 20, command = 'outfits' }
Config.PersonalOutfits = { max = 20, command = 'outfits' }

-- saved job outfits: max per job, 1-50; nameLength = longest name, 5-40. Example: { max = 10, nameLength = 30 }
Config.Outfits = { max = 10, nameLength = 30 }

-- item pictures in inventories that can show one picture per item (ox_inventory). Example: true
Config.ItemPictures = true

-- weight of a piece in grams when the PureFX app set none, 0-5000. WHIP gives every piece this weight; qb-inventory
-- uses the weight of its item line. Example: 300
Config.ItemWeight = 300

-- the admin panel in game, for admins only. command = its name; key = default key or '' for none.
-- Example: { command = 'wardrobeadmin', key = 'F9' }
Config.AdminPanel = { command = 'wardrobeadmin', key = '' }
