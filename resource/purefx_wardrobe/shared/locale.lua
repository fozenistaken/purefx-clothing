local function read(name)
  local ok, d = pcall(json.decode, LoadResourceFile(GetCurrentResourceName(), ('locales/%s.json'):format(name)) or '')
  return ok and type(d) == 'table' and d or {}
end

local texts = read('en')
if Config.Locale ~= 'en' then
  for k, v in pairs(read(tostring(Config.Locale))) do texts[k] = v end
end

Texts = texts

function L(key, ...)
  local t = texts[key]
  if not t then return key end
  if select('#', ...) == 0 then return t end
  return t:format(...)
end
