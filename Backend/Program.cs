using Backend.Extensions;
using Backend.Jobs;
var builder = WebApplication.CreateBuilder(args);

builder.Services.AddDatabase(builder.Configuration);
builder.Services.AddExceptionHandling();
builder.Services.AddSwaggerDocumentation();
builder.Services.AddJwtAuthentication(builder.Configuration);
builder.Services.AddControllers();
builder.Services.AddHostedService<LicenseRenewalService>();

var app = builder.Build();

app.UseExceptionHandling();
app.UseAuthentication();
app.UseAuthorization();
app.UseSwaggerDocumentation();

app.MapControllers();

app.Run();
