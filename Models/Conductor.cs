using System.ComponentModel.DataAnnotations.Schema;

namespace BusTicketing.Models
{
    public class Conductor
    {
        public int Id { get; set; }
        public string Name { get; set; } = string.Empty;
        public string Username { get; set; } = string.Empty;
        public string Password { get; set; } = string.Empty;

        public int FromMunicipalityId { get; set; }
        public Municipality? FromMunicipality { get; set; }

        public int ToMunicipalityId { get; set; }
        public Municipality? ToMunicipality { get; set; }
    }
}
