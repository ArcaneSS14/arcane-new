// Arcane-Start
using System.ComponentModel.DataAnnotations.Schema;

namespace Content.Server.Database;

[Table("dbjob_alternate_title")]
public sealed class DBJobAlternateTitle
{
    [Column("dbjob_alternate_title_id")]
    public int Id { get; set; }
    public Profile Profile { get; set; } = null!;
    public int ProfileId { get; set; }
    public string RoleName { get; set; } = string.Empty;
    public string AlternateTitle { get; set; } = string.Empty;
}
// Arcane-End
