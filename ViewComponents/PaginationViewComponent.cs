using Microsoft.AspNetCore.Mvc;
using SepetMarket.Models.ViewModels;

namespace SepetMarket.ViewComponents;

public class PaginationViewComponent : ViewComponent
{
    public IViewComponentResult Invoke(IPagedResult model)
    {
        return View(model);
    }
}

