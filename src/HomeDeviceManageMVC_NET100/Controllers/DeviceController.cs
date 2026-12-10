using HomeDeviceManageMVC_NET100.ViewModels;
using HomeDevice.Core.Dtos;
using HomeDevice.Core.Entities;
using HomeDevice.Core.Enums;
using HomeDevice.Core.HomeAssistant;
using HomeDevice.Core.Interfaces;
using HomeDevice.Core.Services;
using Microsoft.AspNetCore.Mvc;

namespace HomeDeviceManageMVC_NET100.Controllers
{
    public class DeviceController : Controller
    {
        private readonly IDeviceService _deviceService;

        public DeviceController(IDeviceService deviceService)
        {
            _deviceService = deviceService;
        }

        [HttpGet]
        public async Task<IActionResult> Index([FromQuery] DeviceSearchRequest search, CancellationToken cancellationToken)
        {
            var devices = await _deviceService.SearchAsync(search, cancellationToken);
            return View(new DeviceIndexViewModel { Search = search, Devices = devices });
        }
    }
}
