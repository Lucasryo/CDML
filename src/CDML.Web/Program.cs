using CDML.Aplicacao.Cobranca;
using CDML.Aplicacao.Financeiro;
using CDML.Infraestrutura;
using CDML.Integracoes;
using CDML.Web.Components;

var builder = WebApplication.CreateBuilder(args);

// Add services to the container.
// Cada módulo registra o que é seu no próprio método; este arquivo só os chama.
builder.Services.AddInfraestrutura(builder.Configuration);
builder.Services.AddIntegracoes(builder.Configuration);
builder.Services.AddFinanceiro();
builder.Services.AddCobranca();

builder.Services.AddRazorComponents()
    .AddInteractiveServerComponents();

var app = builder.Build();

// Configure the HTTP request pipeline.
if (!app.Environment.IsDevelopment())
{
    app.UseExceptionHandler("/Error", createScopeForErrors: true);
    // The default HSTS value is 30 days. You may want to change this for production scenarios, see https://aka.ms/aspnetcore-hsts.
    app.UseHsts();
}

app.UseHttpsRedirection();

app.UseStaticFiles();
app.UseAntiforgery();

app.MapRazorComponents<App>()
    .AddInteractiveServerRenderMode();

app.Run();

/// <summary>Ponto de entrada; existe como tipo para os testes de integração subirem a aplicação.</summary>
public partial class Program;
