using CDML.Aplicacao.Recursos;
using CDML.Aplicacao.Analise;
using CDML.Aplicacao.Cobranca;
using CDML.Aplicacao.Consultorio;
using CDML.Aplicacao.Faturamento;
using CDML.Aplicacao.Financeiro;
using CDML.Aplicacao.Recepcao;
using CDML.Aplicacao.Treinamento;
using CDML.Infraestrutura;
using CDML.Infraestrutura.Cobranca;
using CDML.Infraestrutura.Recepcao;
using CDML.Infraestrutura.Treinamento;
using CDML.Integracoes;
using CDML.Web;
using CDML.Web.Components;
using CDML.Web.Entrada;
using CDML.Web.Estaticos;
using CDML.Web.Ligacoes;
using CDML.Web.Previa;
using CDML.Web.Situacao;

var builder = WebApplication.CreateBuilder(args);
// .NET 10: o script do Blazor (_framework/blazor.web.js) passou a ser arquivo estático. Publicado, ele está no wwwroot; rodando
// da pasta de build fora do ambiente Development (os testes de entrada), só o manifesto de arquivos estáticos o acha.
builder.WebHost.UseStaticWebAssets();

// Cada módulo registra o que é seu no próprio método; este arquivo só os chama, nesta ordem:
// as integrações antes da entrada, para o e-mail ligado (SMTP ou arquivo) valer sobre o "não ligado".
builder.Services.AddInfraestrutura(builder.Configuration);
builder.Services.AddIntegracoes(builder.Configuration);
// E-mail (dono, 21/11/2026): o logo e o ícone dos e-mails vêm do próprio domínio do sistema (/email/*.png), pela raiz pública.
builder.Services.AddSingleton(new CDML.Aplicacao.Email.EnderecoPublicoDoSistema(builder.Configuration["Acesso:EnderecoPublico"]));
builder.Services.AddAcesso(builder.Configuration, builder.Environment);
builder.Services.AddFinanceiro();
builder.Services.AddFaturamento();
builder.Services.AddRecepcao();
builder.Services.AddConsultorio();
builder.Services.AddDicom();           // imagens DICOM em PDF (v84): fila, serviço e segundo plano
builder.Services.AddAnalise();
builder.Services.AddRecursos(builder.Environment.EnvironmentName);
builder.Services.AddCobranca();
builder.Services.AddCobrancaNaInfraestrutura(builder.Configuration);
builder.Services.AddWhatsAppNaInfraestrutura(builder.Configuration);
builder.Services.AddPedidosDoPortalNaInfraestrutura(builder.Configuration);
// Treinamento (dono, 21/11/2026): os vídeos por perfil, de uma pasta do servidor (Treinamento__Pasta), fora do pacote.
builder.Services.AddTreinamento();
builder.Services.AddTreinamentoNaInfraestrutura(builder.Configuration);
builder.Services.AddTelas();
builder.Services.AddEstaticosNoNavegador();   // v98 item 8: versão no nome, compressão e cache no navegador

// A prévia (dados fictícios, sem banco de verdade por trás das telas) só com Telas__Previa=true. Nunca em produção.
// A prévia sobre o banco (Telas__PreviaNoBanco=true): as telas no motor real, com o "ver como". Também nunca em produção.
if (builder.Configuration.GetValue<bool>(RegistroDasTelas.ChaveDaPreviaNoBanco))
{
    builder.Services.AddPreviaNoBanco();
}
else if (builder.Configuration.GetValue<bool>(RegistroDasTelas.ChaveDaPrevia))
{
    builder.Services.AddPreviaDasTelas();
}

// Só na prévia: o relógio da clínica numa hora escolhida (capturas dos vídeos de treinamento: dia útil, de manhã).
if ((builder.Configuration.GetValue<bool>(RegistroDasTelas.ChaveDaPrevia) || builder.Configuration.GetValue<bool>(RegistroDasTelas.ChaveDaPreviaNoBanco))
    && builder.Configuration["Previa:Agora"] is { Length: > 0 } agoraDaPrevia)
{
    builder.Services.AddSingleton<CDML.Aplicacao.Portas.IRelogio>(RelogioDaPrevia.De(agoraDaPrevia, builder.Configuration.GetValue<bool>("Previa:RelogioParado")));
}

builder.Services.AddRazorComponents()
    .AddInteractiveServerComponents();

// Telemetria OpenTelemetry e registro em JSON: os dois DESLIGADOS por padrão; só ligam pela configuração
// (Telemetria__Ligada + OTEL_EXPORTER_OTLP_ENDPOINT; Registro__Formato=json). Decisão em docs/decisoes/observabilidade-opentelemetry.md.
var estadoDaTelemetria = builder.Services.AddTelemetria(builder.Configuration);
RegistroDaTelemetria.UsarRegistroEmJson(builder.Logging, builder.Configuration);

var app = builder.Build();
RegistroDaTelemetria.Avisar(app.Logger, estadoDaTelemetria, builder.Configuration);
CDML.Web.Entrada.AvisoDoAmbienteDosRecursos.Avisar(app.Services.GetRequiredService<CDML.Aplicacao.Recursos.AmbienteDosRecursos>(), app.Logger); // F3

// "acesso criar-gestor | senha-provisoria | preparar": comandos de linha que rodam e saem.
if (await app.ExecutarComandoDeAcessoAsync(args))
{
    return;
}

// "semear-ficticio | criar-usuarios-de-teste | semear-clinico": dados e usuários FICTÍCIOS para o teste de uso (docs/implantacao.md).
if (await CDML.Web.Implantacao.ComandosDoSemeador.ExecutarComandoDoSemeadorAsync(app, args))
{
    return;
}

// "importar-amplimed": a importação da base da Amplimed, na máquina do servidor, com o OK do dono (docs/implantacao.md).
if (await CDML.Web.Implantacao.ComandosDaImportacao.ExecutarComandoDaImportacaoAsync(app, args))
{
    return;
}

// v95 "limpar-especialidades": o vínculo de especialidade sai dos dados, uma vez, com backup e o OK do dono (--previa | --confirmar).
if (await CDML.Web.Implantacao.ComandosDaLimpezaDasEspecialidades.ExecutarComandoDaLimpezaAsync(app, args))
{
    return;
}

// v95.1 "arrumar-tipos-da-partida": junta, desativa ou renomeia os tipos que a conversão da partida criou (--previa | --confirmar).
if (await CDML.Web.Implantacao.ComandosDaArrumacaoDosTipos.ExecutarComandoDaArrumacaoAsync(app, args))
{
    return;
}

// Metas de serviço: o tempo de cada pedido HTTP fora do circuito, por molde da rota e classe do código. Primeiro da cadeia, para
// o 500 do tratador de erros também contar (Situacao/MedidorDosPedidos.cs).
app.UseMedidorDosPedidos();

if (!app.Environment.IsDevelopment())
{
    app.UseExceptionHandler("/Error", createScopeForErrors: true);
    app.UseHsts();
}

app.UseHttpsRedirection();

// O mapa do corpo em 3D (dono, 20/11/2026) serve o modelo .glb do próprio sistema, sem CDN: a extensão não vem no padrão.
var tiposDeArquivo = new Microsoft.AspNetCore.StaticFiles.FileExtensionContentTypeProvider();
tiposDeArquivo.Mappings[".glb"] = "model/gltf-binary";
// v98 item 8: a versão no nome do arquivo (cache de um ano), a compressão (Brotli/gzip) e as regras de cache de cada pasta,
// inclusive o ano das imagens dos e-mails (/email/*.png). Regras em Estaticos/EstaticosNoNavegador.cs.
app.UseEstaticosNoNavegador(tiposDeArquivo);
// Endereço sem tela: reexecuta na página de "não encontrada" (com a moldura e a saída) e mantém o 404.
app.UseStatusCodePagesWithReExecute("/nao-encontrada");
app.UseAcesso();
app.UseAntiforgery();
app.UseEntradaVencida();   // B14: formulário da entrada com token vencido volta à entrada com a frase, sem tela técnica

app.MapRazorComponents<App>()
    .AddInteractiveServerRenderMode();
app.MapAcesso();
app.MapWebhookDoWhatsApp();   // fora do login: só a Meta, com o token (GET) ou a assinatura do corpo (POST)
app.MapDicom();          // o exame DICOM (v84): o zip por HTTP, as miniaturas, as imagens e o PDF (ficha e portal)
app.MapTreinamento();      // os arquivos dos vídeos, só para quem está dentro e pode ver aquele vídeo
CDML.Web.Telas.Consultorio.Teleconsulta.TeleconsultaNaWeb.MapTeleconsulta(app);   // v115: a sala de vídeo (desligada por padrão: 404)
app.MapPreviaDasTelas();   // só com Telas__Previa=true: o "ver como" outro perfil; fora da prévia não mapeia nada

app.Run();

/// <summary>Ponto de entrada; existe como tipo para os testes de integração subirem a aplicação.</summary>
public partial class Program;
