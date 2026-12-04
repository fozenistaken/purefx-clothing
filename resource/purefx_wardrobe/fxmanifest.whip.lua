fx_version 'cerulean'
game 'gta5'
lua54 'yes'

name 'purefx_wardrobe'
description 'PureFX clothing: stores, clothing items, worn slots, matching arms and undershirts, changing rooms'
version '1.0.0'

shared_scripts {
  '@whip_core/lib/satellite.lua',
  'config.lua',
  'shared/bridge.lua',
  'shared/locale.lua',
  'shared/pieces.lua',
  'shared/live.lua',
  'shared/look.lua',
  'bridge/ui/common.lua',
  'bridge/framework/common.lua',
  'bridge/ui/whip.lua',
  'bridge/framework/whip.lua',
  'bridge/inventory/whip.lua',
  'bridge/inventory/none.lua',
  'bridge/creator/whip.lua',
  'bridge/creator/purefx.lua',
  'bridge/creator/none.lua',
}

client_scripts {
  'client/ped.lua',
  'client/hair.lua',
  'client/match.lua',
  'client/motion.lua',
  'client/dress.lua',
  'client/camera.lua',
  'client/menu.lua',
  'client/creator.lua',
  'client/shops.lua',
  'client/compat.lua',
  'client/store.lua',
  'client/rooms.lua',
  'client/boss.lua',
  'client/screen.lua',
  'client/pack.lua',
  'client/tryon.lua',
  'client/live.lua',
  'client/api.lua',
  'client/oldnumbers.lua',
  'client/peds.lua',
  'admin/client.lua',
  'client/main.lua',
}

server_scripts {
  '@oxmysql/lib/MySQL.lua',
  'server/guard.lua',
  'server/db.lua',
  'server/records.lua',
  'server/live.lua',
  'server/worn.lua',
  'server/prices.lua',
  'server/store.lua',
  'server/admin.lua',
  'server/oldclothes.lua',
  'server/peds.lua',
  'server/starter.lua',
  'server/looks.lua',
  'server/shops.lua',
  'server/convert.lua',
  'server/import.lua',
  'server/rooms.lua',
  'server/outfits.lua',
  'server/pack.lua',
  'server/remap.lua',
  'server/api.lua',
  'server/main.lua',
}

dependencies { 'whip_core', 'oxmysql' }
whip_requires '1.6'

ui_page 'html/index.html'

files {
  'html/index.html',
  'html/style.css',
  'html/screen.css',
  'html/pf-icons.js',
  'html/store/index.html',
  'html/store/store.css',
  'html/store/store.js',
  'html/creator/index.html',
  'html/creator/creator.css',
  'html/creator/creator.js',
  'html/creator/nui-instant.js',
  'html/app.js',
  'html/inventory/index.html',
  'html/inventory/inventory.css',
  'html/inventory/inventory.js',
  'renderer.js',
  'html/screen.js',
  'html/admin/*',
  'html/fonts/*.ttf',
  'html/pics/index.json',
  'html/pics/**/*.webp',
  'data/*.json',
  'locales/*.json',
  'lists/*.json',
}
