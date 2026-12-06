using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc.RazorPages;
using siem.Data;

namespace siem.Pages.Registrar;

[Authorize(Policy = "RegistrarOrAdmin")]
public class IndexModel : PageModel
{
    private readonly DatabaseHelper _db;

    public IndexModel(DatabaseHelper db)
    {
        _db = db;
    }

    public async Task OnGetAsync()
    {
        // Starter check to confirm DB access; replace with curriculum, offering, and validation queries.
        await using var conn = await _db.OpenConnectionAsync();
    }
}
