namespace BusTicketing.DTOs
{
    public class RoutePresetDto
    {
        public string Label { get; set; } = string.Empty;
        public string FromMunicipality { get; set; } = string.Empty;
        public string ToMunicipality { get; set; } = string.Empty;
        public List<string> RouteMunicipalities { get; set; } = new();
    }
}
