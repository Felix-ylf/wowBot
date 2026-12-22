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
  FullScan = { Events = { ScanStart = 'scan_start', ScanProgress = 'scan_progress', ScanComplete = 'scan_complete', ScanFailed = 'scan_failed' } },
  EventBus = {
    Register = function(_, listener) registered = listener end,
    RegisterSource = function() end,
    Fire = function(_, _, event, text)
      assert(event == 'auctionatordt_export_progress')
      if text == '100%' then assert(AuctionatorDT_Export, '100% requires committed export') end
    end
  }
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
assert(Auctionator.DTExportProgress == '100%', 'visual export status completes')
SlashCmdList.AUCTIONATORDT('')
assert(messages[#messages]:find('本次导出完成', 1, true), 'status must identify current completed export')
local payload = decoded()
assert(payload:find('"unitPriceCopper":100', 1, true), 'integer unit buyout')
assert(not payload:find('"bidCopper"', 1, true), 'analysis omits bidding')
assert(not payload:find('"timeLeft"', 1, true), 'analysis omits time bands')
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
assert(not payload:find('"unitPriceCopper"', 1, true), 'no buyout remains unpriced')
assert(not payload:find('"timeLeft"', 1, true), 'unknown time band must be omitted')
local rows = {}
for i = 1, 600 do rows[i] = { replicateInfo = info, itemLink = '|Hitem:123|h[测试]|h' } end
local previous = AuctionatorDT_Export
registered:ReceiveEvent('scan_start')
registered:ReceiveEvent('scan_progress', 0.45)
SlashCmdList.AUCTIONATORDT('')
assert(messages[#messages]:find('45%', 1, true), 'slash status shows scan progress despite saved data')
SlashCmdList.AUCTIONATORDT('export')
assert(messages[#messages]:find('暂不打开历史数据', 1, true), 'old export must not look like this scan')
registered:ReceiveEvent('scan_complete', rows)
assert(#timers > 0, 'large scan yields across frames')
assert(previous == AuctionatorDT_Export)
assert(Auctionator.DTExportProgress == '0%', 'new export resets visual progress')
SlashCmdList.AUCTIONATORDT('')
assert(messages[#messages]:find('正在合并挂单', 1, true), 'export work reports its own phase')
table.remove(timers, 1)()
SlashCmdList.AUCTIONATORDT('')
assert(messages[#messages]:find('250/600', 1, true), 'aggregation exposes processed row count')
flush()
assert(decoded():find('"sourceListingCount":600', 1, true), 'source count survives aggregation')
assert(decoded():find('"quantity":3000', 1, true), '600 identical rows become one quantity level')
assert(not decoded():find('"sourceIndex":2', 1, true), 'no second row for the same price')
local function priced(total, quantity)
  return { replicateInfo = { [1] = '测试', [3] = quantity, [17] = 123, [10] = total }, itemLink = '|Hitem:123|h[测试]|h' }
end
registered:ReceiveEvent('scan_complete', { priced(10,3), priced(11,3), priced(1,2), priced(0,2) })
flush()
payload = decoded()
assert(payload:find('"unitPriceCopper":3', 1, true), 'fractional copper rounds down')
assert(payload:find('"quantity":6', 1, true), 'rounded prices merge quantity')
assert(payload:find('"unitPriceCopper":0', 1, true), 'sub-copper is zero not missing')
assert(payload:find('"sourceIndex":3', 1, true), 'unpriced remains separate')
local completed = AuctionatorDT_Export
registered:ReceiveEvent('scan_complete', rows)
registered:ReceiveEvent('scan_start')
flush()
assert(AuctionatorDT_Export == completed, 'new scan cancels previous export worker')
registered:ReceiveEvent('scan_failed')
SlashCmdList.AUCTIONATORDT('')
assert(messages[#messages]:find('本次扫描失败', 1, true), 'failure remains visible in status')
registered:ReceiveEvent('scan_complete', nil)
SlashCmdList.AUCTIONATORDT('')
assert(messages[#messages]:find('本次导出失败', 1, true), 'export error remains visible in status')
registered:ReceiveEvent('scan_complete', {})
flush()
SlashCmdList.AUCTIONATORDT('')
assert(messages[#messages]:find('未生成新导出', 1, true), 'empty scan must not claim previous data is fresh')
-- Emit a real SavedVariables fixture for the offline decoder integration check.
io.write('AuctionatorDT_Export = "' .. AuctionatorDT_Export .. '"\n')
