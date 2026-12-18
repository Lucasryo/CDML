using CDML.Aplicacao.Financeiro;
using CDML.Aplicacao.Financeiro.Dados;
using CDML.Aplicacao.Financeiro.Servicos;
using CDML.Aplicacao.Consultorio.Modelos;
using CDML.Aplicacao.Portas;
using CDML.Dominio.Consultorio;
using CDML.Dominio.Faturamento;
using CDML.Dominio.Financeiro;
using CDML.Dominio.Recepcao;

namespace CDML.Aplicacao.Consultorio;

/// <summary>
/// Os atos dos documentos novos, das fichas estruturadas e dos atalhos do médico. Cada ato é um salvamento só; a trilha diz o
/// que foi feito (o código do documento), nunca o conteúdo clínico.
/// </summary>
public sealed partial class ServicoDosDocumentos(IDadosDoFinanceiro dados, IUsuarioAtual usuario, IRelogio relogio, CDML.Aplicacao.Recursos.IServicoDeRecursos? recursos = null)
    : BaseDoConsultorio(dados, usuario, relogio), IServicoDosDocumentos
{
    public Task<Resultado<DocumentoClinicoNaTela>> EmitirAsync(Guid atendimentoId, DocumentoInformado documento, CancellationToken ct = default) =>
        ExecutarAsync(PermissoesDoConsultorio.Atender, async () =>
        {
            ArgumentNullException.ThrowIfNull(documento);
            var at = await MeuAtendimentoAsync(atendimentoId, ct).ConfigureAwait(false);
            var data = await Dados.PrimeiroAsync(Dados.Ler<Agendamento>().Where(x => x.Id == at.AgendamentoId).Select(x => (DateOnly?)x.Data), ct).ConfigureAwait(false) ?? Hoje;
            return await EmitirAsync(OrigemDoDocumento.DoAtendimento(at), data, documento, ct).ConfigureAwait(false);
        }, ct);

    /// <summary>Laudo, encaminhamento, termo ou receita de controle especial sem atendimento (Documentos › Novo documento): data de hoje.</summary>
    public Task<Resultado<DocumentoClinicoNaTela>> EmitirSemAtendimentoAsync(Guid pacienteId, DocumentoInformado documento, CancellationToken ct = default) =>
        EmitirSemAtendimentoAsync(pacienteId, documento, null, ct);

    /// <summary>
    /// Com quem assina escolhido (documentos profissionais, dono 26/11/2026): o Master emite em nome do profissional. A receita de
    /// controle especial nunca sai em nome de outro (a farmácia confere quem prescreveu).
    /// </summary>
    public Task<Resultado<DocumentoClinicoNaTela>> EmitirSemAtendimentoAsync(Guid pacienteId, DocumentoInformado documento, Guid? assinanteId, CancellationToken ct = default) =>
        ExecutarAsync(PermissoesDoConsultorio.Atender, async () =>
        {
            ArgumentNullException.ThrowIfNull(documento);
            var o = await SemAtendimentoAsync(pacienteId, assinanteId, ct).ConfigureAwait(false);
            if (EmNome && documento.Tipo == TipoDeDocumentoClinico.ReceitaDeControleEspecial)
            {
                throw new RegraVioladaException(RotulosDosDocumentos.ControleEspecialSoDoPrescritor, "tipo");
            }

            return await EmitirAsync(o, Hoje, documento, ct).ConfigureAwait(false);
        }, ct);

    private async Task<DocumentoClinicoNaTela> EmitirAsync(OrigemDoDocumento o, DateOnly data, DocumentoInformado documento, CancellationToken ct)
    {
        var texto = documento.Texto;
        var titulo = documento.Titulo;
        if (documento.ModeloId is { } modeloId)
        {
            // O documento nasce do modelo (termo, laudo, encaminhamento) de quem ASSINA (o próprio, ou o escolhido pelo Master).
            // v105: ou um modelo da clínica (vale para todos os profissionais).
            var modelo = await Dados.PrimeiroAsync(Dados.Ler<ModeloDeTexto>().Where(m => m.Id == modeloId && m.ProfissionalId == o.ProfissionalId), ct).ConfigureAwait(false) is { } meu
                ? (meu.Nome, meu.Texto)
                : await DaClinicaParaEmitirAsync(modeloId, documento.Tipo, ct).ConfigureAwait(false);
            texto = string.IsNullOrWhiteSpace(texto) ? modelo.Texto : texto;
            if (string.IsNullOrWhiteSpace(titulo) && documento.Tipo == TipoDeDocumentoClinico.TermoDeConsentimento)
            {
                titulo = ModeloDeTexto.TituloDoTermo(modelo.Nome);
            }

            // v107 (dono, 03/12/2026): o laudo nasce com o NOME do modelo como título ("Ultrassonografia da tireoide"); o médico troca.
            if (string.IsNullOrWhiteSpace(titulo) && documento.Tipo == TipoDeDocumentoClinico.Laudo)
            {
                titulo = modelo.Nome;
            }
        }

        // B54 e documentos profissionais (dono, 27/11: nenhuma chave em tela): a tela manda texto puro; se ainda vier um dado da
        // ficha guardado como chave (modelo antigo), ele é escrito aqui, em QUALQUER documento. O que a ficha não tem some do texto
        // (a tela avisou ao lado); o CID só com a autorização do paciente.
        texto = await PreencherMarcadoresAsync(texto, o, data, documento.CidAutorizadoPeloPaciente ? documento.Cid : null, null, documento.Itens, ct)
            .ConfigureAwait(false);

        var d = DocumentoClinico.Emitir(o, documento.Tipo, titulo, texto, documento.Especialidade, documento.Cid,
            documento.CidAutorizadoPeloPaciente, documento.Itens, documento.ModeloId, data, AutorClinico, Agora);
        // v111: as medidas do laudo ficam junto dele (só as que o texto traz); a folha só leva o texto. Recurso desligado: nenhuma.
        if (documento.Medidas is { Count: > 0 } && await CDML.Aplicacao.Recursos.RecursoNoMotor.LigadoAsync(recursos, CDML.Dominio.Recursos.RecursosDoLaudo.MedidasNoLaudo, ct).ConfigureAwait(false))
        {
            d.GuardarMedidas(documento.Medidas);
        }

        Dados.Adicionar(d);
        var (pacienteDoDocumento, _) = await PacienteAsync(o.PacienteId, ct).ConfigureAwait(false);
        await RegistrarNaCentralAsync(RotulosDosDocumentos.ParaCentral(d.Tipo), d.Id, o, d.Titulo,
            CentralDeDocumentos.Conteudo(d.Titulo, pacienteDoDocumento, data,
                new[] { d.Especialidade is null ? null : $"Para: {d.Especialidade}", d.Texto, d.Cid is null ? null : $"CID {d.Cid}" }.OfType<string>()
                    .Concat(CentralDeDocumentos.Numerados(d.Itens)), AutorClinico.Nome, $"Nº {d.Codigo}"),
            ct).ConfigureAwait(false);
        AuditarDocumento("consultorio.documento", o, $"{RotulosDosDocumentos.Rotulo(d.Tipo)} {d.Codigo} emitido" + (o.AtendimentoId is null ? " sem atendimento" : string.Empty));
        await Dados.SalvarAsync(ct).ConfigureAwait(false);
        return await NaTelaAsync(d, ct).ConfigureAwait(false);
    }

    public Task<Resultado<Guid>> PreencherFichaAsync(Guid atendimentoId, Guid modeloId, IReadOnlyDictionary<string, string?> respostas, CancellationToken ct = default) =>
        ExecutarAsync(PermissoesDoConsultorio.Atender, async () =>
        {
            ArgumentNullException.ThrowIfNull(respostas);
            var at = await MeuAtendimentoAsync(atendimentoId, ct).ConfigureAwait(false);
            var (eu, especialidade) = await EuAsync(ct).ConfigureAwait(false);
            var catalogo = CatalogoDeModelosDeEvolucao.Padrao;
            var modelo = await Dados.PrimeiroAsync(Dados.Ler<ModeloDeFicha>().Where(m => m.Id == modeloId), ct).ConfigureAwait(false)
                ?? await DoCatalogoAsync(catalogo.PorId(modeloId) ?? throw new RegraVioladaException("Modelo não encontrado: recarregue a tela.", "modelo"), ct).ConfigureAwait(false);
            // O modelo da especialidade que veio do catálogo serve a quem o escolheu em "Trocar modelo" (fase 2 da evolução).
            if (!modelo.ServePara(eu, especialidade) && !catalogo.EhDoCatalogo(modelo.Nome, modelo.Especialidade))
            {
                throw new SemPermissaoException("Este modelo é de outro profissional.");
            }

            var ficha = await Dados.PrimeiroAsync(Dados.Consultar<FichaPreenchida>().Where(f => f.AtendimentoId == at.Id && f.Uso == modelo.Uso), ct).ConfigureAwait(false);
            if (ficha is null)
            {
                ficha = FichaPreenchida.Nova(at, modelo.Uso);
                Dados.Adicionar(ficha);
            }

            ficha.Preencher(at, modelo, respostas, Agora);
            Auditar("consultorio.ficha", nameof(AtendimentoClinico), at.Id, $"Ficha de {RotulosDosDocumentos.Rotulo(modelo.Uso).ToLowerInvariant()} gravada");
            await Dados.SalvarAsync(ct).ConfigureAwait(false);
            return ficha.Id;
        }, ct);

    /// <summary>
    /// O modelo do catálogo vira modelo gravado da especialidade na primeira ficha (um só por especialidade: se outro profissional
    /// já o gravou, usa aquele). A partir daí, a clínica o ajusta em Meus modelos; a ficha guarda os campos como estavam.
    /// </summary>
    private async Task<ModeloDeFicha> DoCatalogoAsync(ModeloDoCatalogo doCatalogo, CancellationToken ct)
    {
        var existente = await Dados.PrimeiroAsync(Dados.Ler<ModeloDeFicha>().Where(m => m.Ativo && m.Uso == UsoDoModeloDeFicha.Evolucao
            && m.Nome == doCatalogo.Nome && m.Especialidade == doCatalogo.Especialidade), ct).ConfigureAwait(false);
        if (existente is not null)
        {
            return existente;
        }

        var eu = await ExigirProfissionalAsync(ct).ConfigureAwait(false);
        var novo = ModeloDeFicha.Criar(eu.Id, UsoDoModeloDeFicha.Evolucao, doCatalogo.Nome, doCatalogo.Especialidade,
            doCatalogo.Campos.Select(c => ((string?)c.Rotulo, c.Tipo, c.Unidade)), Agora);
        Dados.Adicionar(novo);
        Auditar("consultorio.modelo-do-catalogo", nameof(ModeloDeFicha), novo.Id, $"Modelo de evolução de {doCatalogo.Especialidade} criado do catálogo (versão {CatalogoDeModelosDeEvolucao.Padrao.Versao})");
        return novo;
    }

    public Task<Resultado<Guid>> SalvarModeloDeFichaAsync(Guid? modeloId, ModeloDeFichaInformado modelo, CancellationToken ct = default) =>
        ExecutarAsync(PermissoesDoConsultorio.Atender, async () =>
        {
            ArgumentNullException.ThrowIfNull(modelo);
            var eu = await ExigirProfissionalAsync(ct).ConfigureAwait(false);
            var campos = (modelo.Campos ?? []).Select(c => ((string?)c.Rotulo, c.Tipo, c.Unidade)).ToList();
            if (modeloId is { } id)
            {
                var m = await MeuAsync(Dados.Consultar<ModeloDeFicha>().Where(x => x.Id == id), x => x.ProfissionalId, eu.Id, ct).ConfigureAwait(false);
                m.Alterar(modelo.Nome, modelo.Especialidade, campos, Agora);
                await Dados.SalvarAsync(ct).ConfigureAwait(false);
                return m.Id;
            }

            var novo = ModeloDeFicha.Criar(eu.Id, modelo.Uso, modelo.Nome, modelo.Especialidade, campos, Agora);
            Dados.Adicionar(novo);
            await Dados.SalvarAsync(ct).ConfigureAwait(false);
            return novo.Id;
        }, ct);

    public Task<Resultado> ArquivarModeloDeFichaAsync(Guid modeloId, CancellationToken ct = default) =>
        ExecutarAsync(PermissoesDoConsultorio.Atender, async () =>
        {
            var eu = await ExigirProfissionalAsync(ct).ConfigureAwait(false);
            var m = await MeuAsync(Dados.Consultar<ModeloDeFicha>().Where(x => x.Id == modeloId), x => x.ProfissionalId, eu.Id, ct).ConfigureAwait(false);
            m.Arquivar(Agora);
            await Dados.SalvarAsync(ct).ConfigureAwait(false);
        }, ct);

    public Task<Resultado<Guid>> SalvarTextoAsync(Guid? modeloId, ModeloDeTextoInformado modelo, CancellationToken ct = default) =>
        modelo?.DaClinica == true ? SalvarDaClinicaAsync(modeloId, modelo, ct) : SalvarMeuTextoAsync(modeloId, modelo!, ct);

    private Task<Resultado<Guid>> SalvarMeuTextoAsync(Guid? modeloId, ModeloDeTextoInformado modelo, CancellationToken ct) =>
        ExecutarAsync(PermissoesDoConsultorio.Atender, async () =>
        {
            ArgumentNullException.ThrowIfNull(modelo);
            // Modelo é texto puro (dono, 27/11/2026): a chave de um modelo antigo não volta a ser gravada.
            modelo = modelo with { Texto = modelo.Texto is null ? null : MarcadoresDoDocumento.SemChaves(modelo.Texto) };
            var eu = await ExigirProfissionalAsync(ct).ConfigureAwait(false);
            if (modelo.Tipo == TipoDeModeloDeTexto.ModeloDaEvolucao)
            {
                // A mesma regra do "Salvar como modelo" do atendimento (ModelosDaEvolucao): um nome, um modelo da evolução por médico.
                var meus = await Dados.ListarAsync(Dados.Ler<ModeloDeTexto>().Where(x => x.ProfissionalId == eu.Id && x.Ativo && x.Tipo == TipoDeModeloDeTexto.ModeloDaEvolucao
                    && x.Id != (modeloId ?? Guid.Empty)).Select(x => x.Nome), ct).ConfigureAwait(false);
                if (meus.Any(n => ModelosDaEvolucao.MesmoNome(n, modelo.Nome)))
                {
                    throw new RegraVioladaException(ModelosDaEvolucao.FraseNomeRepetido, "nome");
                }
            }

            if (modeloId is { } id)
            {
                var m = await MeuAsync(Dados.Consultar<ModeloDeTexto>().Where(x => x.Id == id), x => x.ProfissionalId, eu.Id, ct).ConfigureAwait(false);
                m.Alterar(modelo.Nome, modelo.Texto, Agora);
                m.Compartilhar(modelo.Compartilhado, Agora);
                if (m.Tipo == TipoDeModeloDeTexto.ModeloDaEvolucao)
                {
                    Auditar("consultorio.modelo-da-evolucao", nameof(ModeloDeTexto), m.Id, $"Modelo da evolução \"{m.Nome}\" alterado{(m.Compartilhado ? "; compartilhado com a clínica" : string.Empty)}");
                }

                await Dados.SalvarAsync(ct).ConfigureAwait(false);
                return m.Id;
            }

            var novo = ModeloDeTexto.Criar(eu.Id, modelo.Tipo, modelo.Nome, modelo.Texto, Agora);
            novo.Compartilhar(modelo.Compartilhado, Agora);
            if (novo.Tipo == TipoDeModeloDeTexto.ModeloDaEvolucao)
            {
                Auditar("consultorio.modelo-da-evolucao", nameof(ModeloDeTexto), novo.Id, $"Modelo da evolução \"{novo.Nome}\" criado{(novo.Compartilhado ? "; compartilhado com a clínica" : string.Empty)}");
            }

            Dados.Adicionar(novo);
            await Dados.SalvarAsync(ct).ConfigureAwait(false);
            return novo.Id;
        }, ct);

    public Task<Resultado> ArquivarTextoAsync(Guid modeloId, CancellationToken ct = default) =>
        ExecutarAsync(Usuario.Pode(PermissoesDoConsultorio.ModelosDaClinica) ? PermissoesDoConsultorio.ModelosDaClinica : PermissoesDoConsultorio.Atender, async () =>
        {
            if (await ArquivouODaClinicaAsync(modeloId, ct).ConfigureAwait(false)) return;
            Exigir(PermissoesDoConsultorio.Atender);
            var eu = await ExigirProfissionalAsync(ct).ConfigureAwait(false);
            var m = await MeuAsync(Dados.Consultar<ModeloDeTexto>().Where(x => x.Id == modeloId), x => x.ProfissionalId, eu.Id, ct).ConfigureAwait(false);
            m.Arquivar(Agora);
            await Dados.SalvarAsync(ct).ConfigureAwait(false);
        }, ct);

    public Task<Resultado<Guid>> FavoritarCidAsync(string? cid, string? descricao, CancellationToken ct = default) =>
        ExecutarAsync(PermissoesDoConsultorio.Atender, async () =>
        {
            var eu = await ExigirProfissionalAsync(ct).ConfigureAwait(false);
            var f = CidFavorito.Criar(eu.Id, cid, descricao, Agora);
            var existente = await Dados.PrimeiroAsync(Dados.Ler<CidFavorito>().Where(x => x.ProfissionalId == eu.Id && x.Cid == f.Cid), ct).ConfigureAwait(false);
            if (existente is not null)
            {
                return existente.Id;
            }

            Dados.Adicionar(f);
            await Dados.SalvarAsync(ct).ConfigureAwait(false);
            return f.Id;
        }, ct);

    public Task<Resultado> DesfavoritarCidAsync(Guid favoritoId, CancellationToken ct = default) =>
        ExecutarAsync(PermissoesDoConsultorio.Atender, async () =>
        {
            var eu = await ExigirProfissionalAsync(ct).ConfigureAwait(false);
            var f = await MeuAsync(Dados.Consultar<CidFavorito>().Where(x => x.Id == favoritoId), x => x.ProfissionalId, eu.Id, ct).ConfigureAwait(false);

            // Favorito é preferência do profissional, não prontuário: sai de verdade.
            Dados.Remover(f);
            await Dados.SalvarAsync(ct).ConfigureAwait(false);
        }, ct);

    protected override string FraseDeRepetido(string? indice) => indice switch
    {
        _ when indice?.Contains("AtendimentoId", StringComparison.Ordinal) == true => "A ficha acabou de ser gravada em outra aba: recarregue a tela.",
        _ when indice?.Contains("Cid", StringComparison.Ordinal) == true => "Este CID já está nos seus favoritos.",
        _ => base.FraseDeRepetido(indice),
    };

    private async Task<(Guid Id, string? Especialidade)> EuAsync(CancellationToken ct)
    {
        var eu = await ExigirProfissionalAsync(ct).ConfigureAwait(false);
        var esp = await Dados.PrimeiroAsync(Dados.Ler<ProfissionalDaClinica>().Where(p => p.Id == eu.Id).Select(p => p.Especialidade), ct).ConfigureAwait(false);
        return (eu.Id, esp);
    }

    private async Task<T> MeuAsync<T>(IQueryable<T> consulta, Func<T, Guid> dono, Guid eu, CancellationToken ct)
        where T : class
    {
        var m = await ObterAsync(consulta, "Não encontrado: recarregue a tela.", null, ct).ConfigureAwait(false);
        return dono(m) == eu ? m : throw new SemPermissaoException("Este modelo é de outro profissional: só quem criou altera.");
    }

    private async Task<DocumentoClinicoNaTela> NaTelaAsync(DocumentoClinico d, CancellationToken ct)
    {
        var config = await ConfiguracaoAsync(ct).ConfigureAwait(false);
        var prof = await Dados.PrimeiroAsync(Dados.Ler<ProfissionalDaClinica>().Where(p => p.Id == d.ProfissionalId), ct).ConfigureAwait(false);
        var (paciente, idade) = await PacienteAsync(d.PacienteId, ct).ConfigureAwait(false);
        var cpf = await ConsultasDosDocumentos.CpfAsync(Dados, d.PacienteId, ct).ConfigureAwait(false);
        return ConsultasDosDocumentos.NaTela(d, paciente, idade, cpf, prof, config)
            with { DadosDoPaciente = await FichaDoDocumento.CabecalhoAsync(Dados, d.PacienteId, d.AtendimentoId, Hoje, ct).ConfigureAwait(false) };
    }
}

/// <summary>Os rótulos de tela dos documentos e dos modelos, num lugar só.</summary>
public static class RotulosDosDocumentos
{
    public static string Rotulo(TipoDeDocumentoClinico t) => t switch
    {
        TipoDeDocumentoClinico.Laudo => "Laudo",
        TipoDeDocumentoClinico.Encaminhamento => "Encaminhamento",
        TipoDeDocumentoClinico.TermoDeConsentimento => "Termo de consentimento",
        _ => "Receita de controle especial",
    };

    public static string Rotulo(UsoDoModeloDeFicha u) => u == UsoDoModeloDeFicha.Anamnese ? "Anamnese" : "Evolução";

    public static string Rotulo(TipoDeModeloDeTexto t) => t switch
    {
        TipoDeModeloDeTexto.Laudo => "Laudo",
        TipoDeModeloDeTexto.Encaminhamento => "Encaminhamento",
        TipoDeModeloDeTexto.TermoDeConsentimento => "Termo de consentimento",
        TipoDeModeloDeTexto.ModeloDaEvolucao => "Modelo da evolução",
        TipoDeModeloDeTexto.Atestado => "Atestado",
        TipoDeModeloDeTexto.Receita => "Receita",
        TipoDeModeloDeTexto.PedidoDeExame => "Pedido de exame",
        _ => "Frase da evolução",
    };

    public static string Rotulo(TipoDeCampo t) => t switch
    {
        TipoDeCampo.SimNao => "Sim ou não",
        TipoDeCampo.Numero => "Número",
        _ => "Texto",
    };

    /// <summary>O título da linha no histórico e na ficha ("Encaminhamento a Cardiologia", "Receita de controle especial (2 itens)").</summary>
    public static string TituloNoHistorico(TipoDeDocumentoClinico tipo, string titulo, int itens) => tipo switch
    {
        TipoDeDocumentoClinico.ReceitaDeControleEspecial => $"Receita de controle especial ({itens} {(itens == 1 ? "item" : "itens")})",
        TipoDeDocumentoClinico.Laudo => titulo.StartsWith("Laudo", StringComparison.OrdinalIgnoreCase) ? titulo : $"Laudo: {titulo}",
        TipoDeDocumentoClinico.TermoDeConsentimento => titulo.StartsWith("Termo", StringComparison.OrdinalIgnoreCase) ? titulo : $"Termo: {titulo}",
        _ => titulo,
    };

    /// <summary>O tipo do documento clínico na central de documentos.</summary>
    /// <summary>O nome do tipo, sem conteúdo clínico (a trilha e a auditoria usam este, nunca o título do pedido de exame).</summary>
    public static string Rotulo(TipoNaCentral t) => t switch
    {
        TipoNaCentral.Receita => "Receita",
        TipoNaCentral.Atestado => "Atestado",
        TipoNaCentral.PedidoDeExame => "Pedido de exame",
        TipoNaCentral.DeclaracaoDeComparecimento => "Declaração de comparecimento",
        TipoNaCentral.Laudo => "Laudo",
        TipoNaCentral.Encaminhamento => "Encaminhamento",
        TipoNaCentral.TermoDeConsentimento => "Termo de consentimento",
        _ => "Receita de controle especial",
    };

    /// <summary>A recusa do controle especial em nome de outro (decisão do Chefe, 26/11/2026, regulatória).</summary>
    public const string ControleEspecialSoDoPrescritor =
        "A receita de controle especial é só do próprio prescritor: ela não se emite em nome de outro profissional.";

    public static TipoNaCentral ParaCentral(TipoDeDocumentoClinico t) => t switch
    {
        TipoDeDocumentoClinico.Laudo => TipoNaCentral.Laudo,
        TipoDeDocumentoClinico.Encaminhamento => TipoNaCentral.Encaminhamento,
        TipoDeDocumentoClinico.TermoDeConsentimento => TipoNaCentral.TermoDeConsentimento,
        _ => TipoNaCentral.ReceitaDeControleEspecial,
    };
}
