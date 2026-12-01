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
public sealed partial class ServicoDoWhatsAppDoCrm(IDadosDoFinanceiro dados, IUsuarioAtual usuario, IRelogio relogio, IEnvioDeTemplateDoWhatsApp whatsApp,
    IServicoDeRecursos? recursos = null)
    : ServicoDoFinanceiro(dados, usuario, relogio), IEnvioDeMensagemDoCrm, IServicoDoCrmNaTela, IConversasDoCrm
{
    private static readonly CultureInfo PtBr = CultureInfo.GetCultureInfo("pt-BR");

    /// <summary>Os valores de exemplo da prévia do modelo (fictícios).</summary>
    public static readonly IReadOnlyDictionary<string, string> Exemplo = new Dictionary<string, string>(StringComparer.Ordinal)
    {
        ["primeiro_nome"] = "Ana", ["clinica"] = "Clínica Exemplo", ["profissional"] = "Dra. Exemplo", ["data"] = "24/11/2026", ["hora"] = "09:30",
        ["endereco"] = "Rua Exemplo, 100, Centro", ["atendimento"] = "consulta",   // v100: só nos textos do balcão (wa.me)
    };

    // ───────────── A porta (núcleo do CRM, contrato em PortaDoCrm.cs) ─────────────

    /// <summary>Simulado enquanto a API oficial não está configurada no servidor (o recurso "crm-whatsapp" também é conferido a cada envio).</summary>
    public bool Simulado => !whatsApp.Real;

    /// <summary>O modelo cadastrado para cada modelo do CRM: o ATIVO com a mesma finalidade (o mais novo, se houver mais de um).</summary>
    public static FinalidadeDoModeloDoCrm FinalidadeDe(ModeloDoCrm modelo) => modelo switch
    {
        ModeloDoCrm.Retorno => FinalidadeDoModeloDoCrm.Retorno,
        _ => FinalidadeDoModeloDoCrm.Reativacao,
    };

    public async Task<EnvioDoCrm> EnviarAsync(MensagemDoCrm mensagem, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(mensagem);
        // Uma verdade só (Chefe, 21/11/2026): a confirmação de consulta é do WhatsApp da agenda (ExecutorDaConfirmacaoPorWhatsApp,
        // "Avisar" da Rodada do dia), com o estado único por horário. O CRM não enfileira confirmação nem guarda estado dela.
        if (mensagem.Modelo == ModeloDoCrm.ConfirmacaoDeConsulta)
        {
            return new EnvioDoCrm(whatsApp.Real ? DesfechoExterno.Recusado : DesfechoExterno.Sucesso, null, ConfirmacaoPelaAgenda, !whatsApp.Real);
        }

        // Sem a API oficial e sem modelo cadastrado para isto, o fluxo do CRM segue em simulação (nada sairia de qualquer jeito);
        // com a API ligada, falta de modelo é recusa: a Meta só aceita modelo aprovado.
        var finalidade = FinalidadeDe(mensagem.Modelo);
        if (!whatsApp.Real && !await Dados.ExisteAsync(Dados.Ler<ModeloDeWhatsAppDoCrm>().Where(m => m.Ativo && m.Finalidade == finalidade), ct).ConfigureAwait(false))
        {
            return new EnvioDoCrm(DesfechoExterno.Sucesso, null, "Modo simulado: nada saiu (e ainda não há modelo do WhatsApp cadastrado para isto).", true);
        }

        var r = await ExecutarAsync(PermissoesDaRecepcao.Agendar, () => EnfileirarAsync(mensagem, ct), ct).ConfigureAwait(false);
        if (!r.Sucesso || r.Valor is not { } e)
        {
            return new EnvioDoCrm(DesfechoExterno.Recusado, null, r.Mensagem ?? "O envio foi recusado.", Simulado);
        }

        var desfecho = e switch
        {
            { Situacao: SituacaoDoEnvioDoCrm.Falhou } => DesfechoExterno.Recusado,
            { Incerto: true } => DesfechoExterno.NaoSeSabe,
            _ => DesfechoExterno.Sucesso,
        };
        return new EnvioDoCrm(desfecho, e.IdNaMeta, e.Motivo, e.Simulado);
    }

    /// <summary>
    /// A fila: a mesma chave é o mesmo envio (devolve o que já existe, sem mandar de novo); senão grava, depois tenta uma vez.
    /// </summary>
    private async Task<EnvioDoCrmNaTela> EnfileirarAsync(MensagemDoCrm pedido, CancellationToken ct)
    {
        var chave = (pedido.ChaveDeIdempotencia ?? string.Empty).Trim();
        if (await JaExisteAsync(chave, ct).ConfigureAwait(false) is { } ja)
        {
            return ja with { Duplicado = true };
        }

        var para = TelefoneCelular.Normalizar(pedido.Para)
            ?? throw new RegraVioladaException("O telefone não é um celular brasileiro válido (DDD e 9 dígitos).", "telefone");
        var finalidade = FinalidadeDe(pedido.Modelo);
        var modelo = await Dados.PrimeiroAsync(Dados.Ler<ModeloDeWhatsAppDoCrm>().Where(m => m.Ativo && m.Finalidade == finalidade).OrderByDescending(m => m.CriadoEm), ct)
            .ConfigureAwait(false)
            ?? throw new RegraVioladaException("Não há modelo ativo do WhatsApp para isto: cadastre em Integrações › Modelos do WhatsApp.", "modelo");
        await ConferirRegrasDaMetaAsync(para, pedido.PacienteId, modelo.Categoria, ct).ConfigureAwait(false);
        var variaveis = (pedido.Variaveis ?? new Dictionary<string, string>()).ToDictionary(k => k.Key, k => k.Value, StringComparer.Ordinal);
        var texto = modelo.Preencher(variaveis);
        var envio = EnvioDeWhatsAppDoCrm.Enfileirar(chave, modelo, para, pedido.PacienteId, pedido.AgendamentoId,
            JsonSerializer.Serialize(modelo.Variaveis.ToDictionary(v => v, v => variaveis[v].Trim())), texto, Autor, Agora);
        Dados.Adicionar(envio);
        Auditar("crm.enfileirado", nameof(EnvioDeWhatsAppDoCrm), envio.Id, $"WhatsApp do CRM enfileirado ({modelo.Nome}) para {envio.ParaMascarado}");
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

        return NaTela(await DespacharAsync(envio, ct).ConfigureAwait(false));
    }

    public async Task<EnvioDoCrmNaTela?> SituacaoAsync(string chaveDeIdempotencia, CancellationToken ct = default) =>
        await JaExisteAsync((chaveDeIdempotencia ?? string.Empty).Trim(), ct).ConfigureAwait(false);

    public Task<Resultado<EnvioDoCrmNaTela>> ReenviarAsync(Guid envioId, string motivo, CancellationToken ct = default) =>
        ExecutarAsync(PermissoesDasIntegracoes.Configurar, async () =>
        {
            var envio = await ObterAsync(Dados.Consultar<EnvioDeWhatsAppDoCrm>().Where(e => e.Id == envioId), "Envio não encontrado: recarregue a fila.", "envio", ct).ConfigureAwait(false);
            envio.PrepararReenvio(motivo);
            Auditar("crm.reenvio", nameof(EnvioDeWhatsAppDoCrm), envio.Id, $"Reenvio manual do WhatsApp do CRM ({envio.Modelo}) para {envio.ParaMascarado}", motivo.Trim());
            return NaTela(await DespacharAsync(envio, ct).ConfigureAwait(false));
        }, ct);

    // ───────────── As regras da Meta (políticas do WhatsApp Business, dono 21/11/2026) ─────────────

    /// <summary>Até quantas mensagens iniciadas pela clínica um mesmo número recebe em 24 h (sem spam).</summary>
    public const int MaximoEm24Horas = 3;

    /// <summary>Marketing (retorno, reativação): no máximo um a cada 7 dias para o mesmo número.</summary>
    public const int DiasEntreMarketing = 7;

    /// <summary>As palavras de saída (opt-out) que o paciente manda: o sistema para de enviar sozinho, com trilha.</summary>
    public static readonly IReadOnlyList<string> PalavrasDeSaida = ["parar", "sair", "stop", "parar de receber", "não quero receber", "nao quero receber", "cancelar inscrição"];

    public static bool PedeParaSair(string? texto) =>
        texto is not null && PalavrasDeSaida.Contains(texto.Trim().TrimEnd('.', '!').ToLowerInvariant());

    /// <summary>
    /// Antes de qualquer envio: consentimento (opt-in) do paciente para WhatsApp, registrado com data e origem; no marketing, também
    /// o aceite de convites e sem pedido de não receber; e o limite de frequência por número. Recusa diz o porquê e o que fazer.
    /// </summary>
    private async Task ConferirRegrasDaMetaAsync(string para, Guid? pacienteId, CategoriaDoModeloDoCrm categoria, CancellationToken ct, bool respostaNaJanela = false)
    {
        var contraparte = pacienteId is { } id
            ? await Dados.PrimeiroAsync(Dados.Ler<CDML.Dominio.Cadastros.Contraparte>().Where(c => c.Id == id), ct).ConfigureAwait(false)
            : null;
        if (contraparte is null)
        {
            var candidatos = await Dados.ListarAsync(Dados.Ler<CDML.Dominio.Cadastros.Contraparte>().Where(c => c.Telefone != null && c.Telefone.EndsWith(para.Substring(para.Length - 8))), ct)
                .ConfigureAwait(false);
            contraparte = candidatos.FirstOrDefault(c => TelefoneCelular.Normalizar(c.Telefone) == para);
        }

        if (contraparte is not { Consentimento: { WhatsApp: true, RegistradoEm: not null } })
        {
            throw new RegraVioladaException("Sem o consentimento do paciente para WhatsApp: registre na ficha (com a data e como ele autorizou) antes de mandar.", "consentimento");
        }

        if (categoria == CategoriaDoModeloDoCrm.Marketing)
        {
            var preferencia = await Dados.PrimeiroAsync(Dados.Ler<PreferenciaDeRetencao>().Where(p => p.Id == contraparte.Id), ct).ConfigureAwait(false);
            if (preferencia is not { AceitaConvites: true, NaoRecebe: false })
            {
                throw new RegraVioladaException("Convite (marketing) só para quem aceitou receber convites e não pediu para parar: confira na ficha.", "consentimento");
            }

            var desde = Agora.AddDays(-DiasEntreMarketing);
            var marketingRecente = await Dados.ExisteAsync(
                from e in Dados.Ler<EnvioDeWhatsAppDoCrm>()
                join m in Dados.Ler<ModeloDeWhatsAppDoCrm>() on e.ModeloId equals m.Id
                where e.Para == para && e.EnfileiradoEm >= desde && m.Categoria == CategoriaDoModeloDoCrm.Marketing
                select e.Id, ct).ConfigureAwait(false);
            if (marketingRecente)
            {
                throw new RegraVioladaException($"Este paciente já recebeu um convite nos últimos {DiasEntreMarketing} dias: espere para não virar spam.", "frequencia");
            }
        }

        var ontem = Agora.AddHours(-24);
        if (!respostaNaJanela && await Dados.ContarAsync(Dados.Ler<EnvioDeWhatsAppDoCrm>().Where(e => e.Para == para && e.EnfileiradoEm >= ontem), ct).ConfigureAwait(false) >= MaximoEm24Horas)
        {
            throw new RegraVioladaException($"Este número já recebeu {MaximoEm24Horas} mensagens nas últimas 24 horas: espere para não virar spam.", "frequencia");
        }
    }

    /// <summary>Uma tentativa só. Simulado sem rede; real pela Cloud API, nas três respostas. Nunca repete sozinho.</summary>
    private async Task<EnvioDeWhatsAppDoCrm> DespacharAsync(EnvioDeWhatsAppDoCrm gravado, CancellationToken ct)
    {
        // Depois do salvar do enfileiramento a entidade não é mais acompanhada: relida com rastreamento, o resultado da tentativa
        // é gravado de verdade (no reenvio, é a mesma instância já acompanhada).
        var envio = await Dados.PrimeiroAsync(Dados.Consultar<EnvioDeWhatsAppDoCrm>().Where(e => e.Id == gravado.Id), ct).ConfigureAwait(false) ?? gravado;
        var ligado = recursos is null || await recursos.EstaLigadoAsync(CatalogoDeRecursos.CrmWhatsApp, ct).ConfigureAwait(false);
        if (!ligado || !whatsApp.Real)
        {
            envio.MarcarSimulado(Agora);
            Auditar("crm.simulado", nameof(EnvioDeWhatsAppDoCrm), envio.Id, $"WhatsApp do CRM em modo simulado ({envio.Modelo}): nada saiu");
            await Dados.SalvarAsync(ct).ConfigureAwait(false);
            return envio;
        }

        var valores = JsonSerializer.Deserialize<Dictionary<string, string>>(envio.VariaveisJson) ?? [];
        var r = envio.TextoLivre
            ? await whatsApp.EnviarTextoAsync(envio.Para, envio.Texto, envio.ChaveDeIdempotencia, ct).ConfigureAwait(false)
            : await whatsApp.EnviarAsync(new TemplateDoWhatsApp(envio.Modelo, envio.Idioma, envio.Para,
                valores.Select(kv => (kv.Key, kv.Value)).ToList(), envio.ChaveDeIdempotencia), ct).ConfigureAwait(false);
        switch (r.Desfecho)
        {
            case DesfechoExterno.Sucesso:
                envio.MarcarEnviado(r.IdNaMeta!, Agora);
                break;
            case DesfechoExterno.Recusado:
                envio.MarcarFalhou(r.Motivo ?? "A Meta recusou o envio.", Agora);
                Auditar("crm.falhou", nameof(EnvioDeWhatsAppDoCrm), envio.Id, $"A Meta recusou o WhatsApp do CRM ({envio.Modelo})", envio.Motivo);
                break;
            case DesfechoExterno.NaoConfigurado:
                envio.MarcarSimulado(Agora);
                break;
            default:
                envio.MarcarIncerto(r.Motivo ?? "A Meta não respondeu; a mensagem pode ter saído. Só reenvie se o paciente não recebeu.");
                Auditar("crm.incerto", nameof(EnvioDeWhatsAppDoCrm), envio.Id, $"Sem resposta da Meta para o WhatsApp do CRM ({envio.Modelo}): pode ter saído", envio.Motivo);
                break;
        }

        await Dados.SalvarAsync(ct).ConfigureAwait(false);
        return envio;
    }

    private async Task<EnvioDoCrmNaTela?> JaExisteAsync(string chave, CancellationToken ct) =>
        await Dados.PrimeiroAsync(Dados.Ler<EnvioDeWhatsAppDoCrm>().Where(e => e.ChaveDeIdempotencia == chave), ct).ConfigureAwait(false) is { } e ? NaTela(e) : null;

    internal static EnvioDoCrmNaTela NaTela(EnvioDeWhatsAppDoCrm e) =>
        new(e.Id, e.ChaveDeIdempotencia, e.Modelo, e.Situacao, e.Simulado, false, e.Motivo, e.EnfileiradoEm, e.AgendamentoId)
        {
            Incerto = e.Incerto, IdNaMeta = e.IdNaMeta, ParaMascarado = e.ParaMascarado, Texto = e.Texto, Tentativas = e.Tentativas, Intencao = e.Intencao,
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
        return await ModelosSemPermissaoAsync(false, ct).ConfigureAwait(false);
    }

    private async Task<IReadOnlyList<ModeloDoCrmNaTela>> ModelosSemPermissaoAsync(bool soAtivos, CancellationToken ct)
    {
        var consulta = Dados.Ler<ModeloDeWhatsAppDoCrm>();
        if (soAtivos) consulta = consulta.Where(m => m.Ativo);
        var lista = await Dados.ListarAsync(consulta.OrderBy(m => m.Finalidade).ThenBy(m => m.Nome), ct).ConfigureAwait(false);
        return lista.Select(m => new ModeloDoCrmNaTela(m.Id, m.Nome, m.Idioma, m.Categoria, m.Finalidade, m.Corpo, m.ListaDeBotoes, m.Variaveis, m.Ativo, m.CriadoEm)).ToList();
    }

    public Task<Resultado<Guid>> SalvarModeloAsync(Guid? id, ModeloDoCrmInformado modelo, CancellationToken ct = default) =>
        ExecutarAsync(PermissoesDasIntegracoes.Configurar, async () =>
        {
            ArgumentNullException.ThrowIfNull(modelo);
            if (modelo.Finalidade is FinalidadeDoModeloDoCrm.ConfirmacaoDeConsulta or FinalidadeDoModeloDoCrm.LembreteDeConsulta)
            {
                throw new RegraVioladaException(ConfirmacaoPelaAgenda, "finalidade");
            }

            var nome = (modelo.Nome ?? string.Empty).Trim();
            if (await Dados.ExisteAsync(Dados.Ler<ModeloDeWhatsAppDoCrm>().Where(m => m.Nome == nome && m.Id != (id ?? Guid.Empty)), ct).ConfigureAwait(false))
            {
                throw new RegraVioladaException($"Já existe um modelo chamado {nome}.", "nome");
            }

            ModeloDeWhatsAppDoCrm m;
            if (id is { } existente)
            {
                m = await ObterAsync(Dados.Consultar<ModeloDeWhatsAppDoCrm>().Where(x => x.Id == existente), "Modelo não encontrado: recarregue a tela.", null, ct).ConfigureAwait(false);
                m.Alterar(modelo.Nome!, modelo.Idioma, modelo.Categoria, modelo.Finalidade, modelo.Corpo, modelo.Botoes, Agora);
                Auditar("crm.modelo.alterado", nameof(ModeloDeWhatsAppDoCrm), m.Id, $"Modelo do WhatsApp {m.Nome} alterado");
            }
            else
            {
                m = ModeloDeWhatsAppDoCrm.Criar(modelo.Nome!, modelo.Idioma, modelo.Categoria, modelo.Finalidade, modelo.Corpo, modelo.Botoes, Autor, Agora);
                Dados.Adicionar(m);
                Auditar("crm.modelo.criado", nameof(ModeloDeWhatsAppDoCrm), m.Id, $"Modelo do WhatsApp {m.Nome} cadastrado");
            }

            await Dados.SalvarAsync(ct).ConfigureAwait(false);
            return m.Id;
        }, ct);

    public Task<Resultado> DefinirAtivoAsync(Guid id, bool ativo, CancellationToken ct = default) =>
        ExecutarAsync(PermissoesDasIntegracoes.Configurar, async () =>
        {
            var m = await ObterAsync(Dados.Consultar<ModeloDeWhatsAppDoCrm>().Where(x => x.Id == id), "Modelo não encontrado: recarregue a tela.", null, ct).ConfigureAwait(false);
            m.DefinirAtivo(ativo, Agora);
            Auditar(ativo ? "crm.modelo.ativado" : "crm.modelo.desativado", nameof(ModeloDeWhatsAppDoCrm), m.Id, $"Modelo do WhatsApp {m.Nome} {(ativo ? "ativado" : "desativado")}");
            await Dados.SalvarAsync(ct).ConfigureAwait(false);
        }, ct);

    /// <summary>A confirmação e o lembrete da consulta saem pelo WhatsApp da agenda, não pelo CRM.</summary>
    public const string ConfirmacaoPelaAgenda =
        "A confirmação da consulta sai pelo WhatsApp da agenda (Integrações › WhatsApp; \"Avisar\" na Rodada do dia): o CRM não manda confirmação.";

    /// <summary>
    /// Os textos sugeridos do CRM: o convite de retorno e o convite para voltar (marketing: só com o aceite de convites; sem dado de
    /// saúde). Cadastre na Meta com o mesmo nome. A confirmação e o lembrete da consulta são do WhatsApp da agenda.
    /// </summary>
    public static readonly IReadOnlyList<ModeloDoCrmInformado> Sugeridos =
    [
        new("crm_convite_de_retorno", "pt_BR", CategoriaDoModeloDoCrm.Marketing, FinalidadeDoModeloDoCrm.Retorno,
            "Olá, {{primeiro_nome}}! Está na hora do seu retorno com {{profissional}} na {{clinica}}. Quer que a gente marque um horário?",
            "Quero marcar|Agora não|Parar de receber"),
        new("crm_convite_para_voltar", "pt_BR", CategoriaDoModeloDoCrm.Marketing, FinalidadeDoModeloDoCrm.Reativacao,
            "Olá, {{primeiro_nome}}! Sentimos sua falta na {{clinica}}. Quer marcar um horário?",
            "Quero marcar|Agora não|Parar de receber"),
    ];

    public Task<Resultado<int>> CriarModelosSugeridosAsync(CancellationToken ct = default) =>
        ExecutarAsync(PermissoesDasIntegracoes.Configurar, async () =>
        {
            var existentes = (await Dados.ListarAsync(Dados.Ler<ModeloDeWhatsAppDoCrm>().Select(m => m.Nome), ct).ConfigureAwait(false)).ToHashSet(StringComparer.Ordinal);
            var criados = 0;
            foreach (var s in Sugeridos.Where(s => !existentes.Contains(s.Nome)))
            {
                var m = ModeloDeWhatsAppDoCrm.Criar(s.Nome, s.Idioma, s.Categoria, s.Finalidade, s.Corpo, s.Botoes, Autor, Agora);
                Dados.Adicionar(m);
                Auditar("crm.modelo.criado", nameof(ModeloDeWhatsAppDoCrm), m.Id, $"Modelo do WhatsApp {m.Nome} cadastrado (sugerido)");
                criados++;
            }

            if (criados > 0) await Dados.SalvarAsync(ct).ConfigureAwait(false);
            return criados;
        }, ct);

    public async Task<IReadOnlyList<EnvioDoCrmNaTela>> EnviosAsync(CancellationToken ct = default)
    {
        Exigir(PermissoesDasIntegracoes.Configurar);
        var lista = await Dados.ListarAsync(Dados.Ler<EnvioDeWhatsAppDoCrm>().OrderByDescending(e => e.EnfileiradoEm).Take(200), ct).ConfigureAwait(false);
        return lista.Select(NaTela).ToList();
    }

    public string Previa(string corpo)
    {
        var faltam = ModeloDeWhatsAppDoCrm.VariaveisDo(corpo).Where(v => !Exemplo.ContainsKey(v)).ToList();
        var texto = corpo ?? string.Empty;
        foreach (var (k, v) in Exemplo)
        {
            texto = System.Text.RegularExpressions.Regex.Replace(texto, @"\{\{\s*" + k + @"\s*\}\}", v);
        }

        return faltam.Count == 0 ? texto : texto + string.Format(PtBr, " (variável desconhecida: {0})", string.Join(", ", faltam));
    }
}
