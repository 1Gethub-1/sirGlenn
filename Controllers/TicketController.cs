using System;
using System.Collections.Generic;
using System.Linq;
using System.Security.Claims;
using System.Threading.Tasks;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Rendering;
using Microsoft.EntityFrameworkCore;
using BusTicketing.Data;
using BusTicketing.DTOs;
using BusTicketing.Models;
using BusTicketing.Services.Interfaces;

namespace BusTicketing.Controllers
{
    [Authorize]
    public class TicketController : Controller
    {
        private readonly ILocationService _locationService;
        private readonly ITicketService _ticketService;
        private readonly ApplicationDbContext _db;

        public TicketController(ILocationService locationService, ITicketService ticketService, ApplicationDbContext db)
        {
            _locationService = locationService;
            _ticketService = ticketService;
            _db = db;
        }

        [HttpGet]
        public async Task<IActionResult> Create()
        {
            try
            {
                var conductor = await GetCurrentConductorAsync();
                ViewBag.Municipalities = await GetMunicipalityOptionsAsync(conductor);
                ViewBag.RoutePresets = GetRoutePresets(conductor);
                ViewBag.AssignedRoute = conductor != null ? $"{conductor.FromMunicipality?.Name} → {conductor.ToMunicipality?.Name}" : null;

                var model = new CreateTicketInputDto();
                if (conductor != null)
                {
                    model.FromMunicipalityId = conductor.FromMunicipalityId;
                    model.ToMunicipalityId = conductor.ToMunicipalityId;
                }

                return View(model);
            }
            catch (Exception ex)
            {
                ModelState.AddModelError("", $"Unable to load form: {ex.Message}");
                ViewBag.RoutePresets = GetRoutePresets(null);
                ViewBag.Municipalities = (await _locationService.GetAllMunicipalitiesAsync()).Select(m => new SelectListItem { Value = m.Id.ToString(), Text = m.Name }).ToList();
                return View(new CreateTicketInputDto());
            }
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> Create(CreateTicketInputDto dto)
        {
            var conductor = await GetCurrentConductorAsync();
            await ValidateConductorRouteAsync(dto, conductor);

            try
            {
                if (!ModelState.IsValid)
                {
                    ViewBag.Municipalities = await GetMunicipalityOptionsAsync(conductor);
                    ViewBag.RoutePresets = GetRoutePresets(conductor);
                    ViewBag.AssignedRoute = conductor != null ? $"{conductor.FromMunicipality?.Name} → {conductor.ToMunicipality?.Name}" : null;
                    ViewBag.FromBarangays = dto.FromMunicipalityId > 0 ? (await _locationService.GetBarangaysByMunicipalityAsync(dto.FromMunicipalityId)).Select(b => new SelectListItem { Value = b.Id.ToString(), Text = b.Name }).ToList() : null;
                    ViewBag.ToBarangays = dto.ToMunicipalityId > 0 ? (await _locationService.GetBarangaysByMunicipalityAsync(dto.ToMunicipalityId)).Select(b => new SelectListItem { Value = b.Id.ToString(), Text = b.Name }).ToList() : null;
                    return View(dto);
                }

                var ticketId = await _ticketService.CreateTicketAsync(dto);
                return RedirectToAction(nameof(Receipt), new { id = ticketId });
            }
            catch (Exception ex)
            {
                ModelState.AddModelError("", $"Could not create ticket: {ex.Message}");
                ViewBag.Municipalities = await GetMunicipalityOptionsAsync(conductor);
                ViewBag.RoutePresets = GetRoutePresets(conductor);
                ViewBag.AssignedRoute = conductor != null ? $"{conductor.FromMunicipality?.Name} → {conductor.ToMunicipality?.Name}" : null;
                ViewBag.FromBarangays = dto.FromMunicipalityId > 0 ? (await _locationService.GetBarangaysByMunicipalityAsync(dto.FromMunicipalityId)).Select(b => new SelectListItem { Value = b.Id.ToString(), Text = b.Name }).ToList() : null;
                ViewBag.ToBarangays = dto.ToMunicipalityId > 0 ? (await _locationService.GetBarangaysByMunicipalityAsync(dto.ToMunicipalityId)).Select(b => new SelectListItem { Value = b.Id.ToString(), Text = b.Name }).ToList() : null;
                return View(dto);
            }
        }

        private void ValidateConductorRoute(CreateTicketInputDto dto, Conductor? conductor)
        {
            if (conductor == null) return;

            var routeForward = dto.FromMunicipalityId == conductor.FromMunicipalityId && dto.ToMunicipalityId == conductor.ToMunicipalityId;
            var routeReverse = dto.FromMunicipalityId == conductor.ToMunicipalityId && dto.ToMunicipalityId == conductor.FromMunicipalityId;

            if (!routeForward && !routeReverse)
            {
                ModelState.AddModelError("", "You may only issue tickets for your assigned route.");
            }
        }

        private async Task<Conductor?> GetCurrentConductorAsync()
        {
            if (User?.Identity?.IsAuthenticated != true) return null;
            if (!int.TryParse(User.FindFirst("ConductorId")?.Value, out var conductorId)) return null;
            return await _db.Conductors
                .Include(c => c.FromMunicipality)
                .Include(c => c.ToMunicipality)
                .FirstOrDefaultAsync(c => c.Id == conductorId);
        }

        private async Task<List<SelectListItem>> GetMunicipalityOptionsAsync(Conductor? conductor)
        {
            var municipalities = await _locationService.GetAllMunicipalitiesAsync();
            if (conductor == null)
            {
                return municipalities.Select(m => new SelectListItem { Value = m.Id.ToString(), Text = m.Name }).ToList();
            }

            var route = FindRouteDefinitionForConductor(conductor);
            if (route == null || route.RouteMunicipalities.Count == 0)
            {
                var allowed = new HashSet<int> { conductor.FromMunicipalityId, conductor.ToMunicipalityId };
                return municipalities
                    .Where(m => allowed.Contains(m.Id))
                    .Select(m => new SelectListItem { Value = m.Id.ToString(), Text = m.Name })
                    .ToList();
            }

            var allowedNames = new HashSet<string>(route.RouteMunicipalities, StringComparer.OrdinalIgnoreCase);
            return municipalities
                .Where(m => allowedNames.Contains(m.Name))
                .Select(m => new SelectListItem { Value = m.Id.ToString(), Text = m.Name })
                .ToList();
        }

        private async Task ValidateConductorRouteAsync(CreateTicketInputDto dto, Conductor? conductor)
        {
            if (conductor == null) return;

            var route = FindRouteDefinitionForConductor(conductor);
            if (route == null || route.RouteMunicipalities.Count == 0)
            {
                var routeForward = dto.FromMunicipalityId == conductor.FromMunicipalityId && dto.ToMunicipalityId == conductor.ToMunicipalityId;
                var routeReverse = dto.FromMunicipalityId == conductor.ToMunicipalityId && dto.ToMunicipalityId == conductor.FromMunicipalityId;
                if (!routeForward && !routeReverse)
                {
                    ModelState.AddModelError("", "You may only issue tickets for your assigned route.");
                }
                return;
            }

            var municipalities = await _locationService.GetAllMunicipalitiesAsync();
            var municipalityById = municipalities.ToDictionary(m => m.Id, m => m.Name);
            if (!municipalityById.TryGetValue(dto.FromMunicipalityId, out var fromName) || !municipalityById.TryGetValue(dto.ToMunicipalityId, out var toName))
            {
                ModelState.AddModelError("", "Invalid route selection.");
                return;
            }

            var allowedNames = new HashSet<string>(route.RouteMunicipalities, StringComparer.OrdinalIgnoreCase);
            if (!allowedNames.Contains(fromName) || !allowedNames.Contains(toName))
            {
                ModelState.AddModelError("", "You may only issue tickets for your assigned route.");
            }
        }

        private static RoutePresetDto? FindRouteDefinitionForConductor(Conductor conductor)
        {
            var routeDefinitions = GetRouteDefinitions();
            return routeDefinitions.FirstOrDefault(r =>
                string.Equals(r.FromMunicipality, conductor.FromMunicipality?.Name, StringComparison.OrdinalIgnoreCase) &&
                string.Equals(r.ToMunicipality, conductor.ToMunicipality?.Name, StringComparison.OrdinalIgnoreCase))
                ?? routeDefinitions.FirstOrDefault(r =>
                    string.Equals(r.FromMunicipality, conductor.ToMunicipality?.Name, StringComparison.OrdinalIgnoreCase) &&
                    string.Equals(r.ToMunicipality, conductor.FromMunicipality?.Name, StringComparison.OrdinalIgnoreCase));
        }

        private static List<RoutePresetDto> GetRoutePresets(Conductor? conductor)
        {
            if (conductor != null)
            {
                var route = FindRouteDefinitionForConductor(conductor);
                if (route != null)
                {
                    return new List<RoutePresetDto>
                    {
                        route,
                        new RoutePresetDto
                        {
                            Label = $"{route.ToMunicipality} → {route.FromMunicipality}",
                            FromMunicipality = route.ToMunicipality,
                            ToMunicipality = route.FromMunicipality,
                            RouteMunicipalities = route.RouteMunicipalities.AsEnumerable().Reverse().ToList()
                        }
                    };
                }

                return new List<RoutePresetDto>
                {
                    new RoutePresetDto
                    {
                        Label = $"{conductor.FromMunicipality?.Name} → {conductor.ToMunicipality?.Name}",
                        FromMunicipality = conductor.FromMunicipality?.Name ?? string.Empty,
                        ToMunicipality = conductor.ToMunicipality?.Name ?? string.Empty,
                        RouteMunicipalities = new List<string> { conductor.FromMunicipality?.Name ?? string.Empty, conductor.ToMunicipality?.Name ?? string.Empty }
                    },
                    new RoutePresetDto
                    {
                        Label = $"{conductor.ToMunicipality?.Name} → {conductor.FromMunicipality?.Name}",
                        FromMunicipality = conductor.ToMunicipality?.Name ?? string.Empty,
                        ToMunicipality = conductor.FromMunicipality?.Name ?? string.Empty,
                        RouteMunicipalities = new List<string> { conductor.ToMunicipality?.Name ?? string.Empty, conductor.FromMunicipality?.Name ?? string.Empty }
                    }
                };
            }

            return GetRouteDefinitions();
        }

        private static List<RoutePresetDto> GetRouteDefinitions()
        {
            return new List<RoutePresetDto>
            {
                new RoutePresetDto
                {
                    Label = "Tagbilaran City, Bohol → Talibon, Bohol (via Tubigon)",
                    FromMunicipality = "Tagbilaran City",
                    ToMunicipality = "Talibon",
                    RouteMunicipalities = new List<string>
                    {
                        "Tagbilaran City",
                        "Maribojoc",
                        "Loon",
                        "Calape",
                        "Tubigon",
                        "Clarin",
                        "Inabanga",
                        "Buenavista",
                        "Getafe",
                        "Talibon"
                    }
                },
                new RoutePresetDto
                {
                    Label = "Tagbilaran City, Bohol → Anda, Bohol",
                    FromMunicipality = "Tagbilaran City",
                    ToMunicipality = "Anda",
                    RouteMunicipalities = new List<string> { "Tagbilaran City", "Batuan", "Carmen", "Anda" }
                },
                new RoutePresetDto
                {
                    Label = "Tagbilaran City, Bohol → Guindulman, Bohol",
                    FromMunicipality = "Tagbilaran City",
                    ToMunicipality = "Guindulman",
                    RouteMunicipalities = new List<string> { "Tagbilaran City", "Dauis", "Panglao", "Maribojoc", "Taytay", "Guindulman" }
                }
            };
        }

        [HttpPost]
        public IActionResult ComputeFare([FromForm] double distance)
        {
            try
            {
                if (distance <= 0) return BadRequest(new { error = "Distance must be greater than 0." });
                var fare = _ticketService.ComputeFare(distance);
                return Json(new { recommendedFare = fare });
            }
            catch (Exception ex)
            {
                return StatusCode(500, new { error = ex.Message });
            }
        }

        [HttpPost]
        public async Task<IActionResult> EstimateRoute([FromForm] int fromBarangayId, [FromForm] int toBarangayId)
        {
            try
            {
                if (fromBarangayId <= 0 || toBarangayId <= 0)
                    return BadRequest(new { error = "Both start and end barangays must be selected." });

                var distance = await _ticketService.EstimateDistanceAsync(fromBarangayId, toBarangayId);
                var fare = _ticketService.ComputeFare(distance);

                return Json(new { distance, fare });
            }
            catch (ArgumentException ex)
            {
                return BadRequest(new { error = ex.Message });
            }
            catch (Exception ex)
            {
                return StatusCode(500, new { error = ex.Message });
            }
        }

        [HttpGet]
        public async Task<IActionResult> Receipt(int id)
        {
            try
            {
                var ticket = await _ticketService.GetTicketAsync(id);
                if (ticket == null) return NotFound();
                return View(ticket);
            }
            catch (Exception ex)
            {
                return StatusCode(500, $"Error loading ticket: {ex.Message}");
            }
        }
    }
}