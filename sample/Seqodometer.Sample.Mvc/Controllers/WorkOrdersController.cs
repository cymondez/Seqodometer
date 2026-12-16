using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Seqodometer.Sample.Mvc.Data;
using Seqodometer.Sample.Mvc.Infrastructure;
using Seqodometer.Sample.Mvc.Models;

namespace Seqodometer.Sample.Mvc.Controllers;

public sealed class WorkOrdersController(
    SampleAppDbContext db,
    ISerialDispenserFactory dispenserFactory,
    ISerialDispenserManager dispenserManager,
    ISequenceCodeGenerator sequenceCodeGenerator,
    DemoClock demoClock) : Controller
{
    [HttpGet]
    public async Task<IActionResult> Index(CancellationToken ct)
    {
        var vm = await BuildPageViewModelAsync(new CreateWorkOrderInputModel(), ct);
        return View(vm);
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public IActionResult SetDemoDate(string? demoDate, string? quickDate = null)
    {
        var effectiveDate = quickDate switch
        {
            "__clear" => null,
            { Length: > 0 } => quickDate,
            _ => demoDate,
        };

        if (string.IsNullOrWhiteSpace(effectiveDate))
        {
            Response.Cookies.Delete(DemoClock.DateCookieName);
        }
        else
        {
            Response.Cookies.Append(
                DemoClock.DateCookieName,
                effectiveDate.Trim(),
                new CookieOptions { IsEssential = true, SameSite = SameSiteMode.Lax });
        }

        return RedirectToAction(nameof(Index));
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Create(CreateWorkOrderInputModel form, CancellationToken ct)
    {
        form ??= new CreateWorkOrderInputModel();

        await using var tx = await db.Database.BeginTransactionAsync(ct);
        try
        {
            var dispenser = await dispenserFactory.GetAsync(form.DispenserName, ct);
            var inputs = new Dictionary<string, object?>(StringComparer.OrdinalIgnoreCase)
            {
                ["plant"] = form.PlantKey,
                ["machine"] = form.MachineKey,
                ["order-type"] = "Sale",
            };

            // Counter increment shares the active DbContext & transaction
            var orderNo = await dispenser.NextAsync(inputs, ct);

            var entity = new WorkOrder
            {
                OrderNo = orderNo,
                DispenserName = form.DispenserName,
                PlantKey = form.PlantKey,
                MachineKey = form.MachineKey,
                Description = string.IsNullOrWhiteSpace(form.Description) ? "一般工單" : form.Description.Trim(),
                CreatedAt = await demoClock.GetNowAsync(ct),
            };

            db.WorkOrders.Add(entity);
            await db.SaveChangesAsync(ct);

            if (form.SimulateFailure)
            {
                await tx.RollbackAsync(ct);
                var rollbackVm = (await BuildPageViewModelAsync(form, ct)).WithError(
                    "模擬交易失敗（已驗證自動收號回滾）",
                    $"本次原已取到號碼「{orderNo}」，但因交易回滾（Rollback），工單未寫入且計數遞增已一併收回；下一筆仍可繼續順暢取用「{orderNo}」。",
                    ["取消勾選「模擬寫入失敗」後按「再次儲存」，即可確認號碼被完整收回重發。"]);
                return View("Index", rollbackVm);
            }

            await tx.CommitAsync(ct);

            var okVm = await BuildPageViewModelAsync(new CreateWorkOrderInputModel
            {
                DispenserName = form.DispenserName,
                PlantKey = form.PlantKey,
                MachineKey = form.MachineKey,
                Description = form.Description,
            }, ct);
            return View("Index", new WorkOrderPageViewModel
            {
                Form = okVm.Form,
                AvailableDispensers = okVm.AvailableDispensers,
                Plants = okVm.Plants,
                Machines = okVm.Machines,
                Orders = okVm.Orders,
                ActiveDemoDate = okVm.ActiveDemoDate,
                EffectiveClockDisplay = okVm.EffectiveClockDisplay,
                SuccessMessage = $"工單儲存成功，編號 {orderNo}",
                CreatedOrderNo = orderNo,
            });
        }
        catch (SerialExhaustedException ex)
        {
            await tx.RollbackAsync(ct);
            var failVm = (await BuildPageViewModelAsync(form, ct)).WithError(
                "此期間的可發號碼已用盡，工單未儲存。",
                ex.Message,
                [
                    "不要重複無效取號；請確認發號機容量或等待下一個重編期間。",
                    $"你填寫的機器（{form.MachineKey}）與廠別（{form.PlantKey}）資料已完整保留。",
                ]);
            return View("Index", failVm);
        }
        catch (SerialDispenserNotFoundException ex)
        {
            await tx.RollbackAsync(ct);
            var failVm = (await BuildPageViewModelAsync(form, ct)).WithError(
                $"找不到發號機「{ex.DispenserName}」，工單未儲存。",
                "目前系統中尚未建立此發號機設定。",
                [
                    "請先前往「發號機管理」依 4 步驟精靈建立 work-order，或從上方改選其他已建立的發號機。",
                    "你填寫的表單資料已完整保留，建立完發號機後即可回來儲存。",
                ]);
            return View("Index", failVm);
        }
        catch (SeqodometerException ex)
        {
            await tx.RollbackAsync(ct);
            var failVm = (await BuildPageViewModelAsync(form, ct)).WithError(
                "欄位值或發號規則無效，工單未儲存。",
                ex.Message,
                ["請重新選擇合法的廠別／機器設備後再試。"]);
            return View("Index", failVm);
        }
        catch (DbUpdateException ex)
        {
            await tx.RollbackAsync(ct);
            var failVm = (await BuildPageViewModelAsync(form, ct)).WithError(
                "工單資料儲存失敗（唯一限制或資料庫異常），計數已隨交易回滾。",
                ex.InnerException?.Message ?? ex.Message,
                ["建議先檢查工單清單確認是否已寫入，再決定是否重試。"]);
            return View("Index", failVm);
        }
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> NextStaticCode(CancellationToken ct)
    {
        var code = await sequenceCodeGenerator.NextAsync("member", ct);
        var vm = await BuildPageViewModelAsync(new CreateWorkOrderInputModel(), ct);
        return View("Index", new WorkOrderPageViewModel
        {
            Form = vm.Form,
            AvailableDispensers = vm.AvailableDispensers,
            Plants = vm.Plants,
            Machines = vm.Machines,
            Orders = vm.Orders,
            ActiveDemoDate = vm.ActiveDemoDate,
            EffectiveClockDisplay = vm.EffectiveClockDisplay,
            StaticMemberCode = code,
        });
    }

    private async Task<WorkOrderPageViewModel> BuildPageViewModelAsync(
        CreateWorkOrderInputModel form,
        CancellationToken ct)
    {
        var dispensers = await dispenserManager.ListAsync(ct);
        var orders = await db.WorkOrders
            .AsNoTracking()
            .OrderByDescending(static x => x.Id)
            .Take(20)
            .ToListAsync(ct);

        var now = await demoClock.GetNowAsync(ct);

        return new WorkOrderPageViewModel
        {
            Form = form,
            AvailableDispensers = dispensers,
            Plants = PlantValueSource.All,
            Machines = MachineValueSource.All,
            Orders = orders,
            ActiveDemoDate = demoClock.GetActiveDemoDateString(),
            EffectiveClockDisplay = now.ToString("yyyy-MM-dd HH:mm"),
        };
    }
}

file static class WorkOrderViewModelExtensions
{
    public static WorkOrderPageViewModel WithError(
        this WorkOrderPageViewModel vm,
        string title,
        string detail,
        IReadOnlyList<string> suggestions)
        => new()
        {
            Form = vm.Form,
            AvailableDispensers = vm.AvailableDispensers,
            Plants = vm.Plants,
            Machines = vm.Machines,
            Orders = vm.Orders,
            ActiveDemoDate = vm.ActiveDemoDate,
            EffectiveClockDisplay = vm.EffectiveClockDisplay,
            ErrorTitle = title,
            ErrorDetail = detail,
            ErrorSuggestions = suggestions,
        };
}
