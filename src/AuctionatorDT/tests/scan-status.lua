-- Run from AuctionatorDT with Lua. Exercises both auction-house layouts.
Auctionator = {
  FullScan = { Events = { ScanStart = 'start', ScanProgress = 'progress', ScanComplete = 'complete', ScanFailed = 'failed' } },
  IncrementalScan = { Events = { ScanStart = 'i_start', ScanProgress = 'i_progress', ScanComplete = 'i_complete', ScanFailed = 'i_failed' } },
  EventBus = { Register = function() end }
}
for _, mode in ipairs({ 'Source_LegacyAH', 'Source_ModernAH' }) do
  dofile(mode .. '/Tabs/Auctionator/Mixins/ScanStatus.lua')
  Auctionator.DTExportProgress = nil
  local text
  local view = setmetatable({ Text = { SetText = function(_, value) text = value end } }, { __index = AuctionatorFullScanStatusMixin })
  view:OnLoad()
  view:OnShow()
  assert(text == '扫描 —   导出 —')
  view:ReceiveEvent('start')
  view:ReceiveEvent('auctionatordt_export_progress', '等待扫描')
  view:ReceiveEvent('progress', 0.5)
  assert(text == '扫描 50%   导出 等待扫描')
  view:ReceiveEvent('complete')
  view:ReceiveEvent('auctionatordt_export_progress', '65%')
  assert(text == '扫描 100%   导出 65%')
  view:OnShow()
  assert(text == '扫描 100%   导出 65%', 'reopening must preserve progress')
  view:ReceiveEvent('auctionatordt_export_progress', '100%')
  assert(text == '扫描 100%   导出 100%')
  view:ReceiveEvent('auctionatordt_export_progress', '失败')
  assert(text == '扫描 100%   导出 失败')
end
