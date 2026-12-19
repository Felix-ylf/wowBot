AuctionatorFullScanStatusMixin = {}

function AuctionatorFullScanStatusMixin:OnLoad()
  Auctionator.EventBus:Register(self, {
    'auctionatordt_export_progress',
    Auctionator.IncrementalScan.Events.ScanStart,
    Auctionator.IncrementalScan.Events.ScanProgress,
    Auctionator.IncrementalScan.Events.ScanComplete,
    Auctionator.IncrementalScan.Events.ScanFailed,
    Auctionator.FullScan.Events.ScanStart,
    Auctionator.FullScan.Events.ScanProgress,
    Auctionator.FullScan.Events.ScanComplete,
    Auctionator.FullScan.Events.ScanFailed,
  })
end

function AuctionatorFullScanStatusMixin:RefreshStatus()
  self.Text:SetText('扫描 ' .. (self.scanText or '—') .. '   导出 ' .. (Auctionator.DTExportProgress or '—'))
end

function AuctionatorFullScanStatusMixin:OnShow()
  self:RefreshStatus()
end

function AuctionatorFullScanStatusMixin:ReceiveEvent(event, eventData)
  if event == 'auctionatordt_export_progress' then
    Auctionator.DTExportProgress = eventData
    self:RefreshStatus()
    return
  end
  if event == Auctionator.IncrementalScan.Events.ScanStart or event == Auctionator.FullScan.Events.ScanStart then
    self.scanText = "0%"

  elseif event == Auctionator.IncrementalScan.Events.ScanProgress or event == Auctionator.FullScan.Events.ScanProgress then
    self.scanText = tostring(math.floor(eventData*100)) .. "%"

  elseif event == Auctionator.IncrementalScan.Events.ScanComplete or event == Auctionator.FullScan.Events.ScanComplete then
    self.scanText = "100%"

  else
    self.scanText = "失败"
  end
  self:RefreshStatus()
end
