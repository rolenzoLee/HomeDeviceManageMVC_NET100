using HomeDevice.Core.Interfaces;
using Microsoft.AspNetCore.Mvc;

namespace HomeDeviceManageMVC_NET100.Controllers;

/// <summary>網路拓樸樹狀圖</summary>
public class TopologyController : Controller
{
    private readonly IDeviceService _deviceService;

    public TopologyController(IDeviceService deviceService)
    {
        _deviceService = deviceService;
    }

    // GET /Topology
    [HttpGet]
    public async Task<IActionResult> Index(CancellationToken cancellationToken) =>
        View(await _deviceService.GetTopologyAsync(cancellationToken));
}
