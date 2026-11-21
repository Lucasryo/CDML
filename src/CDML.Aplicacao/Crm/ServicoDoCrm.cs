using System.Globalization;
using System.Text.Json;
using CDML.Aplicacao.Financeiro;
using CDML.Aplicacao.Financeiro.Dados;
using CDML.Aplicacao.Financeiro.Servicos;
using CDML.Aplicacao.Integracoes;
using CDML.Aplicacao.Portas;
using CDML.Aplicacao.Recepcao;
using CDML.Aplicacao.Recursos;
using CDML.Dominio.Crm;
using CDML.Dominio.Financeiro;
using CDML.Dominio.Recepcao;
using CDML.Dominio.Recursos;

namespace CDML.Aplicacao.Crm;

/// <summary>
/// O lado WhatsApp do CRM: os modelos (templates) da clínica e a fila de saída. Regra do projeto: a mesma chave é o mesmo envio,
/// nada se repete sozinho e o reenvio é de uma pessoa, com motivo. Enquanto a API oficial não estiver configurada no servidor (ou
/// o recurso "crm-whatsapp" estiver desligado), nada vai à rede: o envio fica "enviado (simulado)".
/// </summary>
public sealed class ServicoDoCrm(IDadosDoFinanceiro dados, IUsuarioAtual usuario, IRelogio relogio, IEnvioDeTemplateDoWhatsApp whatsApp,
    IServicoDeRecursos? recursos = null)
    : ServicoDoFinanceiro(dados, usuario, relogio), IEnvioDeMensagemDoCrm, IServicoDoCrmNaTela
{
    private static readonly CultureInfo PtBr = CultureInfo.GetCultureInfo("pt-BR");

    /// <summary>Os valores de exemplo da prévia do modelo (fictícios).</summary>
    public static readonly IReadOnlyDictionary<string, string> Exemplo = new Dictionary<string, string>(StringComparer.Ordinal)
    {
        ["primeiro_nome"] = "Ana", ["clinica"] = "Clínica Exemplo", ["profissional"] = "Dra. Exemplo", ["data"] = "24/11/2026", ["hora"] = "09:30",
    };

    // ───────────── A porta (núcleo do CRM) ─────────────

    public Task<Resultado<EnvioDoCrmNaTela>> EnfileirarAsync(PedidoDoCrm pedido, CancellationToken ct = default) =>
        ExecutarAsync(PermissoesDaRecepcao.Agendar, async () =>
        {
            ArgumentNullException.ThrowIfNull(pedido);
            var chave = (pedido.ChaveDeIdempotencia ?? string.Empty).Trim();
            if (await JaExisteAsync(chave, ct).ConfigureAwait(false) is { } ja)
            {
                return ja with { Duplicado = true };
            }

            var para = TelefoneCelular.Normalizar(pedido.Telefone)
                ?? throw new RegraVioladaException("O telefone não é um celular brasileiro válido (DDD e 9 dígitos).", "telefone");
            var nome = (pedido.Modelo ?? string.Empty).Trim();
            var modelo = await ObterAsync(Dados.Ler<ModeloDoCrm>().Where(m => m.Nome == nome), $"O modelo {nome} não está cadastrado em Modelos do WhatsApp.", "modelo", ct)
                .ConfigureAwait(false);
            var variaveis = (pedido.Variaveis ?? new Dictionary<string, string>()).ToDictionary(k => k.Key, k => k.Value, StringComparer.Ordinal);
            var texto = modelo.Preencher(variaveis);
            var envio = EnvioDoCrm.Enfileirar(chave, modelo, para, pedido.PacienteId, pedido.AgendamentoId,
                JsonSerializer.Serialize(modelo.Variaveis.ToDictionary(v => v, v => variaveis[v].Trim())), texto, Autor, Agora);
            Dados.Adicionar(envio);
            Auditar("crm.enfileirado", nameof(EnvioDoCrm), envio.Id, $"WhatsApp do CRM enfileirado ({modelo.Nome}) para {envio.ParaMascarado}");
            try
            {
                await Dados.SalvarAsync(ct).ConfigureAwait(false);
            }
            catch (RegistroRepetidoException)
            {
                // Dois pedidos com a mesma chave ao mesmo tempo: o outro gravou primeiro; vale o dele.
                Dados.Descartar();
                return (await JaExisteAsync(chave, ct).ConfigureAwait(false))! with { Duplicado = true };
            }

            await DespacharAsync(envio, ct).ConfigureAwait(false);
            return NaTela(envio);
        }, ct);

    public async Task<EnvioDoCrmNaTela?> SituacaoAsync(string chaveDeIdempotencia, CancellationToken ct = default) =>
        await JaExisteAsync((chaveDeIdempotencia ?? string.Empty).Trim(), ct).ConfigureAwait(false);

    public Task<Resultado<EnvioDoCrmNaTela>> ReenviarAsync(Guid envioId, string motivo, CancellationToken ct = default) =>
        ExecutarAsync(PermissoesDasIntegracoes.Configurar, async () =>
        {
            var envio = await ObterAsync(Dados.Consultar<EnvioDoCrm>().Where(e => e.Id == envioId), "Envio não encontrado: recarregue a fila.", "envio", ct).ConfigureAwait(false);
            envio.PrepararReenvio(motivo);
            Auditar("crm.reenvio", nameof(EnvioDoCrm), envio.Id, $"Reenvio manual do WhatsApp do CRM ({envio.Modelo}) para {envio.ParaMascarado}", motivo.Trim());
            await DespacharAsync(envio, ct).ConfigureAwait(false);
            return NaTela(envio);
        }, ct);

    /// <summary>Uma tentativa só. Simulado sem rede; real pela Cloud API, nas três respostas. Nunca repete sozinho.</summary>
    private async Task DespacharAsync(EnvioDoCrm envio, CancellationToken ct)
    {
        var ligado = recursos is null || await recursos.EstaLigadoAsync(CatalogoDeRecursos.CrmWhatsApp, ct).ConfigureAwait(false);
        if (!ligado || !whatsApp.Real)
        {
            envio.MarcarSimulado(Agora);
            Auditar("crm.simulado", nameof(EnvioDoCrm), envio.Id, $"WhatsApp do CRM em modo simulado ({envio.Modelo}): nada saiu");
            await Dados.SalvarAsync(ct).ConfigureAwait(false);
            return;
        }

        var valores = JsonSerializer.Deserialize<Dictionary<string, string>>(envio.VariaveisJson) ?? [];
        var r = await whatsApp.EnviarAsync(new TemplateDoWhatsApp(envio.Modelo, envio.Idioma, envio.Para,
            valores.Select(kv => (kv.Key, kv.Value)).ToList(), envio.ChaveDeIdempotencia), ct).ConfigureAwait(false);
        switch (r.Desfecho)
        {
            case DesfechoExterno.Sucesso:
                envio.MarcarEnviado(r.IdNaMeta!, Agora);
                break;
            case DesfechoExterno.Recusado:
                envio.MarcarFalhou(r.Motivo ?? "A Meta recusou o envio.", Agora);
                Auditar("crm.falhou", nameof(EnvioDoCrm), envio.Id, $"A Meta recusou o WhatsApp do CRM ({envio.Modelo})", envio.Motivo);
                break;
            case DesfechoExterno.NaoConfigurado:
                envio.MarcarSimulado(Agora);
                break;
            default:
                envio.MarcarIncerto(r.Motivo ?? "A Meta não respondeu; a mensagem pode ter saído. Só reenvie se o paciente não recebeu.");
                Auditar("crm.incerto", nameof(EnvioDoCrm), envio.Id, $"Sem resposta da Meta para o WhatsApp do CRM ({envio.Modelo}): pode ter saído", envio.Motivo);
                break;
        }

        await Dados.SalvarAsync(ct).ConfigureAwait(false);
    }

    private async Task<EnvioDoCrmNaTela?> JaExisteAsync(string chave, CancellationToken ct) =>
        await Dados.PrimeiroAsync(Dados.Ler<EnvioDoCrm>().Where(e => e.ChaveDeIdempotencia == chave), ct).ConfigureAwait(false) is { } e ? NaTela(e) : null;

    internal static EnvioDoCrmNaTela NaTela(EnvioDoCrm e) =>
        new(e.Id, e.ChaveDeIdempotencia, e.Modelo, e.Situacao, e.Simulado, false, e.Motivo, e.EnfileiradoEm, e.AgendamentoId)
        {
            Incerto = e.Incerto, ParaMascarado = e.ParaMascarado, Texto = e.Texto, Tentativas = e.Tentativas, Intencao = e.Intencao,
            EnviadoEm = e.EnviadoEm, EntregueEm = e.EntregueEm, LidoEm = e.LidoEm, RespondidoEm = e.RespondidoEm, FalhouEm = e.FalhouEm,
        };

    // ───────────── A tela ─────────────

    public async Task<ModoDoCrm> ModoAsync(CancellationToken ct = default)
    {
        var ligado = recursos is null || await recursos.EstaLigadoAsync(CatalogoDeRecursos.CrmWhatsApp, ct).ConfigureAwait(false);
        var pendencias = new List<string>();
        if (!ligado) pendencias.Add("O recurso \"WhatsApp do CRM\" está desligado em Configuração › Recursos.");
        if (!whatsApp.Real) pendencias.AddRange(whatsApp.Pendencias);
        return new ModoDoCrm(!ligado || !whatsApp.Real, ligado, whatsApp.Real, pendencias);
    }

    public async Task<IReadOnlyList<ModeloDoCrmNaTela>> ModelosAsync(CancellationToken ct = default)
    {
        Exigir(PermissoesDasIntegracoes.Configurar);
        var lista = await Dados.ListarAsync(Dados.Ler<ModeloDoCrm>().OrderBy(m => m.Finalidade).ThenBy(m => m.Nome), ct).ConfigureAwait(false);
        return lista.Select(m => new ModeloDoCrmNaTela(m.Id, m.Nome, m.Idioma, m.Categoria, m.Finalidade, m.Corpo, m.ListaDeBotoes, m.Variaveis, m.Ativo, m.CriadoEm)).ToList();
    }

    public Task<Resultado<Guid>> SalvarModeloAsync(Guid? id, ModeloDoCrmInformado modelo, CancellationToken ct = default) =>
        ExecutarAsync(PermissoesDasIntegracoes.Configurar, async () =>
        {
            ArgumentNullException.ThrowIfNull(modelo);
            var nome = (modelo.Nome ?? string.Empty).Trim();
            if (await Dados.ExisteAsync(Dados.Ler<ModeloDoCrm>().Where(m => m.Nome == nome && m.Id != (id ?? Guid.Empty)), ct).ConfigureAwait(false))
            {
                throw new RegraVioladaException($"Já existe um modelo chamado {nome}.", "nome");
            }

            ModeloDoCrm m;
            if (id is { } existente)
            {
                m = await ObterAsync(Dados.Consultar<ModeloDoCrm>().Where(x => x.Id == existente), "Modelo não encontrado: recarregue a tela.", null, ct).ConfigureAwait(false);
                m.Alterar(modelo.Nome!, modelo.Idioma, modelo.Categoria, modelo.Finalidade, modelo.Corpo, modelo.Botoes, Agora);
                Auditar("crm.modelo.alterado", nameof(ModeloDoCrm), m.Id, $"Modelo do WhatsApp {m.Nome} alterado");
            }
            else
            {
                m = ModeloDoCrm.Criar(modelo.Nome!, modelo.Idioma, modelo.Categoria, modelo.Finalidade, modelo.Corpo, modelo.Botoes, Autor, Agora);
                Dados.Adicionar(m);
                Auditar("crm.modelo.criado", nameof(ModeloDoCrm), m.Id, $"Modelo do WhatsApp {m.Nome} cadastrado");
            }

            await Dados.SalvarAsync(ct).ConfigureAwait(false);
            return m.Id;
        }, ct);

    public Task<Resultado> DefinirAtivoAsync(Guid id, bool ativo, CancellationToken ct = default) =>
        ExecutarAsync(PermissoesDasIntegracoes.Configurar, async () =>
        {
            var m = await ObterAsync(Dados.Consultar<ModeloDoCrm>().Where(x => x.Id == id), "Modelo não encontrado: recarregue a tela.", null, ct).ConfigureAwait(false);
            m.DefinirAtivo(ativo, Agora);
            Auditar(ativo ? "crm.modelo.ativado" : "crm.modelo.desativado", nameof(ModeloDoCrm), m.Id, $"Modelo do WhatsApp {m.Nome} {(ativo ? "ativado" : "desativado")}");
            await Dados.SalvarAsync(ct).ConfigureAwait(false);
        }, ct);

    public async Task<IReadOnlyList<EnvioDoCrmNaTela>> EnviosAsync(CancellationToken ct = default)
    {
        Exigir(PermissoesDasIntegracoes.Configurar);
        var lista = await Dados.ListarAsync(Dados.Ler<EnvioDoCrm>().OrderByDescending(e => e.EnfileiradoEm).Take(200), ct).ConfigureAwait(false);
        return lista.Select(NaTela).ToList();
    }

    public string Previa(string corpo)
    {
        var faltam = ModeloDoCrm.VariaveisDo(corpo).Where(v => !Exemplo.ContainsKey(v)).ToList();
        var texto = corpo ?? string.Empty;
        foreach (var (k, v) in Exemplo)
        {
            texto = System.Text.RegularExpressions.Regex.Replace(texto, @"\{\{\s*" + k + @"\s*\}\}", v);
        }

        return faltam.Count == 0 ? texto : texto + string.Format(PtBr, " (variável desconhecida: {0})", string.Join(", ", faltam));
    }
}
