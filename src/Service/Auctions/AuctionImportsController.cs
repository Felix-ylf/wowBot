using System.ComponentModel.DataAnnotations;
using System.Data.Common;
using System.Security.Claims;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using cn.felix.wowBot.Model.Auctions;

namespace cn.felix.wowBot.Service.Auctions;

[ApiController, Authorize, Route("api/auctions/imports")]
public sealed class AuctionImportsController(AuctionImportService importer, ILogger<AuctionImportsController> logger) : ControllerBase
{
    [HttpPost, DisableRequestSizeLimit]
    public async Task<ActionResult<AuctionImportResponse>> Import(AuctionImportRequest request, CancellationToken ct)
    {
        if (!long.TryParse(User.FindFirstValue("sub"), out var userId)) return Unauthorized();
        try { return Ok(await importer.ImportAsync(request, userId, ct)); }
        catch (OverflowException) { return BadRequest(new { error = "汇总数量超出支持范围。" }); }
        catch (ValidationException ex) { return BadRequest(new { error = ex.Message }); }
        catch (AuctionImportConflictException ex) { return Conflict(new { error = ex.Message }); }
        catch (DbUpdateException ex)
        {
            logger.LogWarning(ex, "拍卖行导入写入失败");
            return Conflict(new { error = "数据库写入冲突，本次已回滚。请重试；持续失败时检查服务端数据库日志。" });
        }
        catch (DbException ex)
        {
            logger.LogWarning(ex, "拍卖行导入事务失败");
            return Conflict(new { error = "数据库事务未完成，请重试同一份数据；持续失败时检查服务端数据库日志。" });
        }
    }
}
