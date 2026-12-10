using System.Text.Json;
using Microsoft.AspNetCore.SignalR;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.EntityFrameworkCore;
using System.Threading.RateLimiting;

var builder = WebApplication.CreateBuilder(args);
var allowedOrigins = (builder.Configuration["AllowedOrigins"] ?? "http://localhost:5173")
    .Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);

var databaseProvider = builder.Configuration["DatabaseProvider"] ?? "Sqlite";
var connectionString = builder.Configuration.GetConnectionString("Default") ?? "Data Source=melomix-voting.db";
builder.Services.AddDbContext<AppDb>(options =>
{
    if (databaseProvider.Equals("Postgres", StringComparison.OrdinalIgnoreCase))
        options.UseNpgsql(connectionString);
    else
        options.UseSqlite(connectionString);
});
builder.Services.AddSignalR();
builder.Services.AddCors(o => o.AddPolicy("frontend", p =>
    p.WithOrigins(allowedOrigins).AllowAnyHeader().AllowAnyMethod().AllowCredentials()));
builder.Services.AddRateLimiter(o =>
{
    o.AddFixedWindowLimiter("votes", options =>
    {
        options.PermitLimit = 8;
        options.Window = TimeSpan.FromMinutes(1);
        options.QueueLimit = 0;
        options.AutoReplenishment = true;
    });
});

var app = builder.Build();
app.UseCors("frontend");
app.UseRateLimiter();

using (var scope = app.Services.CreateScope())
{
    var db = scope.ServiceProvider.GetRequiredService<AppDb>();
    await db.Database.EnsureCreatedAsync();
    if (!await db.Songs.AnyAsync())
    {
        db.Songs.AddRange(
            new Song { Title = "Hukum", Artist = "Jailer", Genre = "Tamil Kuthu" },
            new Song { Title = "Arabic Kuthu", Artist = "Beast", Genre = "Tamil Kuthu" },
            new Song { Title = "Vaathi Coming", Artist = "Master", Genre = "Tamil Kuthu" },
            new Song { Title = "Aaluma Doluma", Artist = "Vedalam", Genre = "Tamil Kuthu" },
            new Song { Title = "Jimikki Kammal", Artist = "Velipadinte Pusthakam", Genre = "Malayalam Beats" },
            new Song { Title = "Malare", Artist = "Premam", Genre = "Malayalam Beats" },
            new Song { Title = "Naatu Naatu", Artist = "RRR", Genre = "Party Hits" },
            new Song { Title = "Why This Kolaveri Di", Artist = "3", Genre = "Throwback" },
            new Song { Title = "Despacito", Artist = "Luis Fonsi", Genre = "International" },
            new Song { Title = "Titanium", Artist = "David Guetta ft. Sia", Genre = "International" }
        );
    }
    if (!await db.Settings.AnyAsync())
        db.Settings.Add(new EventSetting { Id = 1, IsOpen = false, EventName = "MELOMIX 2.0" });
    await db.SaveChangesAsync();
}

app.MapGet("/", () => Results.Ok(new { app = "MELOMIX 2.0 Voting API", status = "running" }));
app.MapGet("/api/songs", async (AppDb db) =>
    await db.Songs.OrderBy(s => s.Genre).ThenBy(s => s.Title)
        .Select(s => new { s.Id, s.Title, s.Artist, s.Genre }).ToListAsync());

app.MapGet("/api/state", async (AppDb db) =>
{
    var state = await db.Settings.FindAsync(1);
    return Results.Ok(new { state!.EventName, state.IsOpen, state.EndsAtUtc });
});

app.MapGet("/api/results", async (AppDb db) =>
{
    var songs = await db.Songs.AsNoTracking().ToListAsync();
    var votes = await db.Votes.AsNoTracking().ToListAsync();
    var counts = songs.Select(s => new
    {
        s.Id, s.Title, s.Artist, s.Genre,
        Votes = votes.Count(v => JsonSerializer.Deserialize<List<int>>(v.SongIdsJson)!.Contains(s.Id))
    }).OrderByDescending(x => x.Votes).ThenBy(x => x.Title).ToList();
    return Results.Ok(new { TotalVoters = votes.Count, Songs = counts });
});

app.MapPost("/api/votes", async (VoteRequest request, AppDb db, IHubContext<VoteHub> hub) =>
{
    var state = await db.Settings.FindAsync(1);
    if (state is null || !state.IsOpen)
        return Results.BadRequest(new { message = "Voting is currently closed." });
    if (state.EndsAtUtc is not null && state.EndsAtUtc <= DateTime.UtcNow)
    {
        state.IsOpen = false;
        await db.SaveChangesAsync();
        return Results.BadRequest(new { message = "Voting has ended." });
    }
    if (string.IsNullOrWhiteSpace(request.VoterId) || request.VoterId.Length > 100)
        return Results.BadRequest(new { message = "Invalid voter identity." });
    var ids = request.SongIds?.Distinct().ToList() ?? new List<int>();
    if (ids.Count is < 1 or > 3)
        return Results.BadRequest(new { message = "Choose between 1 and 3 songs." });
    var validCount = await db.Songs.CountAsync(s => ids.Contains(s.Id));
    if (validCount != ids.Count)
        return Results.BadRequest(new { message = "One or more selected songs are invalid." });
    if (await db.Votes.AnyAsync(v => v.VoterId == request.VoterId))
        return Results.Conflict(new { message = "A vote has already been submitted from this browser." });

    db.Votes.Add(new Vote
    {
        VoterId = request.VoterId,
        SongIdsJson = JsonSerializer.Serialize(ids),
        CreatedAtUtc = DateTime.UtcNow
    });
    try { await db.SaveChangesAsync(); }
    catch (DbUpdateException) { return Results.Conflict(new { message = "A vote has already been submitted." }); }

    await hub.Clients.All.SendAsync("ResultsUpdated");
    return Results.Ok(new { message = "Your vote has been counted. Thank you!" });
}).RequireRateLimiting("votes");

app.MapPost("/api/admin/start", async (AdminAction request, HttpContext ctx, AppDb db, IHubContext<VoteHub> hub) =>
{
    if (!Authorized(ctx, builder.Configuration["AdminKey"])) return Results.Unauthorized();
    var state = await db.Settings.FindAsync(1);
    state!.IsOpen = true;
    state.EndsAtUtc = request.Minutes is > 0 and <= 60 ? DateTime.UtcNow.AddMinutes(request.Minutes.Value) : null;
    await db.SaveChangesAsync();
    await hub.Clients.All.SendAsync("StateUpdated");
    return Results.Ok(new { state.IsOpen, state.EndsAtUtc });
});

app.MapPost("/api/admin/stop", async (HttpContext ctx, AppDb db, IHubContext<VoteHub> hub) =>
{
    if (!Authorized(ctx, builder.Configuration["AdminKey"])) return Results.Unauthorized();
    var state = await db.Settings.FindAsync(1);
    state!.IsOpen = false;
    state.EndsAtUtc = null;
    await db.SaveChangesAsync();
    await hub.Clients.All.SendAsync("StateUpdated");
    return Results.Ok(new { state.IsOpen });
});

app.MapPost("/api/admin/reset", async (HttpContext ctx, AppDb db, IHubContext<VoteHub> hub) =>
{
    if (!Authorized(ctx, builder.Configuration["AdminKey"])) return Results.Unauthorized();
    db.Votes.RemoveRange(db.Votes);
    await db.SaveChangesAsync();
    await hub.Clients.All.SendAsync("ResultsUpdated");
    return Results.Ok(new { message = "All votes cleared." });
});

app.MapPost("/api/admin/songs", async (SongRequest request, HttpContext ctx, AppDb db) =>
{
    if (!Authorized(ctx, builder.Configuration["AdminKey"])) return Results.Unauthorized();
    if (string.IsNullOrWhiteSpace(request.Title) || string.IsNullOrWhiteSpace(request.Genre))
        return Results.BadRequest(new { message = "Song title and genre are required." });
    var song = new Song { Title = request.Title.Trim(), Artist = request.Artist?.Trim() ?? "", Genre = request.Genre.Trim() };
    db.Songs.Add(song);
    await db.SaveChangesAsync();
    return Results.Ok(new { song.Id, song.Title, song.Artist, song.Genre });
});

app.MapHub<VoteHub>("/hubs/votes");
app.Run();

static bool Authorized(HttpContext ctx, string? key) =>
    !string.IsNullOrWhiteSpace(key) &&
    ctx.Request.Headers.TryGetValue("x-admin-key", out var supplied) &&
    string.Equals(supplied.ToString(), key, StringComparison.Ordinal);

record VoteRequest(string VoterId, List<int> SongIds);
record AdminAction(int? Minutes);
record SongRequest(string Title, string? Artist, string Genre);

class Song { public int Id { get; set; } public string Title { get; set; } = ""; public string Artist { get; set; } = ""; public string Genre { get; set; } = ""; }
class Vote { public int Id { get; set; } public string VoterId { get; set; } = ""; public string SongIdsJson { get; set; } = "[]"; public DateTime CreatedAtUtc { get; set; } }
class EventSetting { public int Id { get; set; } public string EventName { get; set; } = ""; public bool IsOpen { get; set; } public DateTime? EndsAtUtc { get; set; } }
class AppDb(DbContextOptions<AppDb> options) : DbContext(options)
{
    public DbSet<Song> Songs => Set<Song>();
    public DbSet<Vote> Votes => Set<Vote>();
    public DbSet<EventSetting> Settings => Set<EventSetting>();
    protected override void OnModelCreating(ModelBuilder model)
    {
        model.Entity<Vote>().HasIndex(v => v.VoterId).IsUnique();
    }
}
class VoteHub : Hub { }
