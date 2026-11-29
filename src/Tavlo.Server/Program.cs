using Tavlo.Engine.Blackjack;
using Tavlo.Engine.Core;
using Tavlo.Engine.Random;
using Tavlo.Server.Hubs;
using Tavlo.Server.Rooms;

var builder = WebApplication.CreateBuilder(args);

builder.Services.AddSingleton(TimeProvider.System);
builder.Services.AddSingleton<IRandomSource, CryptoRandomSource>();   // game shuffles
// Room codes always use crypto randomness, independent of the game's source.
builder.Services.AddSingleton(sp => new RoomRegistry(new CryptoRandomSource(), sp.GetRequiredService<TimeProvider>()));
builder.Services.AddSingleton<RoomConnections>();
builder.Services.AddSingleton(_ =>
{
    var games = new GameRegistry();
    games.Register(new BlackjackGame());
    return games;
});
builder.Services.AddHostedService<RoomExpiryService>();
builder.Services.AddSignalR();

var app = builder.Build();

app.UseDefaultFiles();
app.UseStaticFiles();
app.MapHub<GameHub>("/hubs/game");
app.MapFallbackToFile("index.html");

app.Run();

public partial class Program;
