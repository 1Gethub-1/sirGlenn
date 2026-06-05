using System.Globalization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using BusTicketing.Data;

namespace BusTicketing.Controllers
{
    public class AdminController : Controller
    {
        private readonly ApplicationDbContext _db;

        public AdminController(ApplicationDbContext db)
        {
            _db = db;
        }

        public async Task<IActionResult> Index()
        {
            var totalTickets = await _db.Tickets.CountAsync();
            var totalSales = await _db.Tickets.SumAsync(t => (decimal?)t.Fare) ?? 0m;

            var routes = await _db.Tickets
                .Include(t => t.FromBarangay).ThenInclude(b => b.Municipality)
                .Include(t => t.ToBarangay).ThenInclude(b => b.Municipality)
                .GroupBy(t => new { From = t.FromBarangay.Municipality.Name, To = t.ToBarangay.Municipality.Name })
                .Select(g => new {
                    From = g.Key.From,
                    To = g.Key.To,
                    Count = g.Count(),
                    Revenue = g.Sum(x => x.Fare)
                })
                .OrderByDescending(x => x.Count)
                .Take(20)
                .ToListAsync();

            var model = new AdminDashboardViewModel
            {
                TotalTickets = totalTickets,
                TotalSales = totalSales,
                TopRoutes = routes.Select(r => new RouteSummary { From = r.From, To = r.To, Tickets = r.Count, Revenue = r.Revenue }).ToList()
            };

            return View(model);
        }

        [HttpGet]
        public async Task<IActionResult> ExportSalesCsv()
        {
            var rows = await _db.Tickets
                .Include(t => t.FromBarangay).ThenInclude(b => b.Municipality)
                .Include(t => t.ToBarangay).ThenInclude(b => b.Municipality)
                .OrderBy(t => t.DateCreated)
                .Select(t => new {
                    Date = t.DateCreated,
                    FromMunicipality = t.FromBarangay.Municipality.Name,
                    FromBarangay = t.FromBarangay.Name,
                    ToMunicipality = t.ToBarangay.Municipality.Name,
                    ToBarangay = t.ToBarangay.Name,
                    Distance = t.Distance,
                    Fare = t.Fare
                })
                .ToListAsync();

            var csv = new System.Text.StringBuilder();
            csv.AppendLine("Date,FromMunicipality,FromBarangay,ToMunicipality,ToBarangay,Distance,Fare");
            foreach (var r in rows)
            {
                var line = string.Format(CultureInfo.InvariantCulture, "{0},{1},{2},{3},{4},{5:0.00},{6:0.00}",
                    r.Date.ToString("s"), EscapeCsv(r.FromMunicipality), EscapeCsv(r.FromBarangay), EscapeCsv(r.ToMunicipality), EscapeCsv(r.ToBarangay), r.Distance, r.Fare);
                csv.AppendLine(line);
            }

            var bytes = System.Text.Encoding.UTF8.GetBytes(csv.ToString());
            return File(bytes, "text/csv", "sales_export.csv");
        }

        private static string EscapeCsv(string s)
        {
            if (s == null) return "";
            if (s.Contains(',') || s.Contains('"') || s.Contains('\n'))
            {
                return '"' + s.Replace("\"", "\"\"") + '"';
            }
            return s;
        }
    }

    public class AdminDashboardViewModel
    {
        public int TotalTickets { get; set; }
        public decimal TotalSales { get; set; }
        public List<RouteSummary> TopRoutes { get; set; } = new();
    }

    public class RouteSummary
    {
        public string From { get; set; } = string.Empty;
        public string To { get; set; } = string.Empty;
        public int Tickets { get; set; }
        public decimal Revenue { get; set; }
    }
}
