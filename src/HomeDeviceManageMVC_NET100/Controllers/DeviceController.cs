using HomeDevice.Core.Common;
using HomeDevice.Core.Dtos;
using HomeDevice.Core.Interfaces;
using HomeDeviceManageMVC_NET100.ViewModels;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Rendering;

namespace HomeDeviceManageMVC_NET100.Controllers;

public class DeviceController : Controller
{
    internal const string MessageKey = "Message";

    private readonly IDeviceService _deviceService;

    public DeviceController(IDeviceService deviceService)
    {
        _deviceService = deviceService;
    }

    // GET /Device?Name=&Type=&Status=&FloorId=&RoomId=
    [HttpGet]
    public async Task<IActionResult> Index([FromQuery] DeviceQuery query, CancellationToken cancellationToken)
    {
        var devices = await _deviceService.SearchAsync(query, cancellationToken);
        var rooms = await _deviceService.GetRoomOptionsAsync(cancellationToken);

        var model = DeviceSearchViewModel.From(query);
        model.Devices = devices.Select(DeviceListItemViewModel.From).ToList();
        model.FloorOptions = rooms
            .DistinctBy(r => r.FloorId)
            .Select(r => new SelectListItem(r.FloorName, r.FloorId.ToString()));
        model.RoomOptions = BuildRoomOptions(rooms);
        return View(model);
    }

    [HttpGet]
    public async Task<IActionResult> Details(int id, CancellationToken cancellationToken)
    {
        var result = await _deviceService.GetByIdAsync(id, cancellationToken);
        return result.NotFound ? NotFound() : View(result.Value);
    }

    [HttpGet]
    public async Task<IActionResult> Create(CancellationToken cancellationToken)
    {
        var model = new DeviceFormViewModel();
        await PrepareFormAsync(model, cancellationToken);
        return View(model);
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Create(DeviceFormViewModel form, CancellationToken cancellationToken)
    {
        if (ModelState.IsValid)
        {
            var result = await _deviceService.CreateAsync(form.ToInput(), cancellationToken);
            if (result.Succeeded)
            {
                TempData[MessageKey] = $"已新增設備「{form.Name?.Trim()}」";
                return RedirectToAction(nameof(Details), new { id = result.Value });
            }

            AddErrors(result);
        }

        await PrepareFormAsync(form, cancellationToken);
        return View(form);
    }

    [HttpGet]
    public async Task<IActionResult> Edit(int id, CancellationToken cancellationToken)
    {
        var result = await _deviceService.GetByIdAsync(id, cancellationToken);
        if (result.NotFound)
        {
            return NotFound();
        }

        var model = DeviceFormViewModel.From(result.Value!);
        await PrepareFormAsync(model, cancellationToken);
        return View(model);
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Edit(int id, DeviceFormViewModel form, CancellationToken cancellationToken)
    {
        form.Id = id;
        if (ModelState.IsValid)
        {
            var result = await _deviceService.UpdateAsync(id, form.ToInput(), cancellationToken);
            if (result.NotFound)
            {
                return NotFound();
            }

            if (result.Succeeded)
            {
                TempData[MessageKey] = $"已更新設備「{form.Name?.Trim()}」";
                return RedirectToAction(nameof(Details), new { id });
            }

            AddErrors(result);
        }

        await PrepareFormAsync(form, cancellationToken);
        return View(form);
    }

    [HttpGet]
    public async Task<IActionResult> Delete(int id, CancellationToken cancellationToken)
    {
        var result = await _deviceService.GetByIdAsync(id, cancellationToken);
        return result.NotFound ? NotFound() : View(result.Value);
    }

    [HttpPost]
    [ActionName("Delete")]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> DeleteConfirmed(int id, CancellationToken cancellationToken)
    {
        var result = await _deviceService.DeleteAsync(id, cancellationToken);
        if (result.NotFound)
        {
            return NotFound();
        }

        if (!result.Succeeded)
        {
            // 例如下游還有設備：留在確認頁並顯示原因
            AddErrors(result);
            var device = await _deviceService.GetByIdAsync(id, cancellationToken);
            return device.NotFound ? NotFound() : View(nameof(Delete), device.Value);
        }

        TempData[MessageKey] = "已刪除設備";
        return RedirectToAction(nameof(Index));
    }

    private void AddErrors(ServiceResult result)
    {
        foreach (var (field, message) in result.Errors)
        {
            ModelState.AddModelError(field, message);
        }
    }

    private async Task PrepareFormAsync(DeviceFormViewModel model, CancellationToken cancellationToken)
    {
        var rooms = await _deviceService.GetRoomOptionsAsync(cancellationToken);
        model.RoomOptions = BuildRoomOptions(rooms);

        var uplinks = await _deviceService.GetUplinkOptionsAsync(model.Id, cancellationToken);
        model.UplinkOptions = uplinks
            .Select(d => new SelectListItem($"{d.Name}（{d.FloorName} {d.Type.GetDisplayName()}）", d.Id.ToString()))
            .ToList();

        model.PadHaEntityRows();
    }

    /// <summary>房間下拉選單，依樓層分組（optgroup）</summary>
    private static List<SelectListItem> BuildRoomOptions(IReadOnlyList<RoomOptionDto> rooms)
    {
        var groups = rooms
            .Select(r => r.FloorId)
            .Distinct()
            .ToDictionary(id => id, id => new SelectListGroup { Name = rooms.First(r => r.FloorId == id).FloorName });

        return rooms
            .Select(r => new SelectListItem(r.Name, r.Id.ToString()) { Group = groups[r.FloorId] })
            .ToList();
    }
}
