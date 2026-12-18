-- Run from AuctionatorDT: lua tests/export.lua (or fengari tests/export.lua).
local frames, timers, messages = {}, {}, {}
local registered
print = function(text) messages[#messages + 1] = text end
function CreateFrame()
  local frame = {}
  function frame:RegisterEvent() end
  function frame:SetScript(event, callback) self[event] = callback end
  frames[#frames + 1] = frame
  return frame
end
C_Timer = { After = function(_, callback) timers[#timers + 1] = callback end }
SlashCmdList = {}
function GetBuildInfo() return '1.16.0', '12345', '', 16001 end
function time() return 1800000000 end
function GetTime() return 123.5 end
function GetLocale() return 'zhCN' end
function GetRealmName() return '测试服' end
function UnitFactionGroup() return 'Alliance' end
function UnitGUID() return 'Player-test' end
C_Item = { GetItemInfo = function() return nil end }
Auctionator = {
  FullScan = { Events = { ScanComplete = 'scan_complete' } },
  EventBus = { Register = function(_, listener) registered = listener end }
}
dofile('AuctionatorDT.lua')
frames[1].OnEvent()
assert(registered, 'scan listener must register')
local function flush()
  while #timers > 0 do table.remove(timers, 1)() end
end
local function decoded()
  return AuctionatorDT_Export:gsub('..', function(hex) return string.char(tonumber(hex, 16)) end)
end
local info = { [1] = '中文"物品\\名称\n', [3] = 5, [4] = 2, [8] = 100, [10] = 500, [11] = 120, [17] = 123 }
registered:ReceiveEvent('scan_complete', {
  { replicateInfo = info, itemLink = '|Hitem:123:0|h[测试]|h', timeLeft = 0 },
  { replicateInfo = { [3] = 0, [17] = 123 }, itemLink = 'invalid' }
})
flush()
local first = AuctionatorDT_Export
local payload = decoded()
assert(payload:find('"buyoutCopper":500', 1, true), 'buyout is total stack copper')
assert(payload:find('"bidCopper":120', 1, true), 'current bid takes precedence')
assert(payload:find('"timeLeft":"0"', 1, true), 'zero time band must survive')
assert(payload:find('"skippedCount":1', 1, true))
assert(payload:find('中文\\"物品\\\\名称\\u000a', 1, true), 'JSON escaping and UTF-8')
registered:ReceiveEvent('scan_complete', {})
flush()
assert(first == AuctionatorDT_Export, 'empty scan must preserve last export')
info[10], info[11] = 0, 0
registered:ReceiveEvent('scan_complete', { { auctionInfo = info, itemLink = '|Hitem:123|h[测试]|h' } })
flush()
payload = decoded()
assert(not payload:find('"buyoutCopper"', 1, true), 'no buyout must be omitted')
assert(payload:find('"bidCopper":100', 1, true), 'fallback to starting bid')
assert(not payload:find('"timeLeft"', 1, true), 'unknown time band must be omitted')
local rows = {}
for i = 1, 600 do rows[i] = { replicateInfo = info, itemLink = '|Hitem:123|h[测试]|h' } end
local previous = AuctionatorDT_Export
registered:ReceiveEvent('scan_complete', rows)
assert(#timers > 0, 'large scan yields across frames')
assert(previous == AuctionatorDT_Export)
flush()
assert(decoded():find('"sourceIndex":600', 1, true), 'all rows survive batching')
-- Emit a real SavedVariables fixture for the offline decoder integration check.
io.write('AuctionatorDT_Export = "' .. AuctionatorDT_Export .. '"\n')
