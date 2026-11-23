using Microsoft.AspNetCore.Mvc;

namespace HomeDeviceManageMVC_NET100.Controllers
{
    public class DeviceController : Controller
    {
        public IActionResult Index()
        {
            return View();
        }
    }
}
