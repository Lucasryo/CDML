using System.Collections.Concurrent;
using System.Globalization;
using System.Text;
using CDML.Aplicacao.Consultorio;
using CDML.Aplicacao.Portas;
using CDML.Dominio.Consultorio;
using CDML.Dominio.Financeiro;
using CDML.Web.Contratos;

namespace CDML.Web.Previa;

/// <summary>
/// O núcleo clínico na prévia, em memória e com dados fictícios, enquanto o motor (consultorio/clinico-nucleo) não chega à main:
/// alergias e problemas por paciente, uma base pequena de medicamentos, a central de documentos montada sobre o histórico do
/// consultório da prévia (número sequencial, código de conferência, 2ª via e cancelamento com motivo) e um registro de leituras
/// do prontuário. As regras da tela são as do contrato: recusa com a frase junto do campo, nada se apaga.
/// </summary>
public sealed class ClinicoDaPrevia
{
    private sealed record Registro(DocumentoNaCentral Doc, string Conteudo);

    /// <summary>v111: o documento (pelo id de origem) foi cancelado na central da prévia.</summary>
    public bool CanceladoNaPrevia(Guid origemId) => _documentos.TryGetValue(origemId, out var r) && r.Doc.Situacao == SituacaoNaCentral.Cancelado;

    /// <summary>v119: o número do documento que substituiu este na correção, ou nulo.</summary>
    public string? SubstituidoNaPrevia(Guid origemId) => _documentos.TryGetValue(origemId, out var r) ? r.Doc.SubstituidoPorNumero : null;

    /// <summary>v119: o número do documento na central da prévia ("2026/0003"), ou nulo antes de a central o numerar.</summary>
    public string? NumeroNaPrevia(Guid id) => _documentos.TryGetValue(id, out var r) ? r.Doc.Numero : null;

    /// <summary>v119 ("Corrigir"): a frase da recusa quando o documento não está válido na central da prévia; nulo quando corrige.</summary>
    public string? FraseSeNaoCorrige(Guid antigoId)
    {
        lock (_trava)
        {
            return !_documentos.TryGetValue(antigoId, out var r) ? "Não encontrei o documento a corrigir. Abra a Central de documentos do paciente e tente de novo."
                : r.Doc.Situacao == SituacaoNaCentral.Cancelado ? "Este documento já foi cancelado: não há o que corrigir."
                : r.Doc.Tipo == TipoNaCentral.DeclaracaoDeComparecimento ? "A declaração de comparecimento não se corrige: emita outra."
                : null;
        }
    }

    /// <summary>
    /// v119 na prévia: registra o documento novo (com número) e, no mesmo passo, cancela o antigo com "Corrigido: substituído pelo nº X",
    /// os dois apontando um para o outro. A mesma frase do motor (<see cref="CDML.Dominio.Consultorio.DocumentoNaCentralDeDocumentos.MotivoDaCorrecao"/>).
    /// </summary>
    public void SubstituirNaPrevia(Guid antigoId, Guid novoId, TipoNaCentral tipo, string titulo, string? detalhe, Guid pacienteId, string paciente, string profissional,
        DateTimeOffset emitidoEm, Guid? atendimentoId, string? motivo, string autor, DateTimeOffset agora)
    {
        lock (_trava)
        {
            if (FraseSeNaoCorrige(antigoId) is not null || !_documentos.TryGetValue(antigoId, out var antigo)) return;
            var numero = ++_ultimoNumero;
            var novo = new DocumentoNaCentral(novoId, tipo, titulo, $"{emitidoEm:yyyy}/{numero:0000}", CodigoDaPrevia(novoId), pacienteId, paciente, profissional, emitidoEm,
                SituacaoNaCentral.Valido, null, null, null, 0, novoId, atendimentoId, CorrigeNumero: antigo.Doc.Numero);
            var conteudo = string.Join("\n", new[] { $"{RotulosDoClinico.Rotulo(tipo)} nº {novo.Numero}", titulo, detalhe }.Where(x => !string.IsNullOrWhiteSpace(x)));
            _documentos[novoId] = new Registro(novo, conteudo);
            _documentos[antigoId] = antigo with
            {
                Doc = antigo.Doc with
                {
                    Situacao = SituacaoNaCentral.Cancelado, CanceladoEm = agora, CanceladoPor = autor, SubstituidoPorNumero = novo.Numero,
                    MotivoDoCancelamento = CDML.Dominio.Consultorio.DocumentoNaCentralDeDocumentos.MotivoDaCorrecao(novo.Numero, motivo),
                },
            };
        }
    }

    private readonly ConcurrentDictionary<Guid, List<AlergiaOuProblemaNaTela>> _problemas = new();
    private readonly ConcurrentDictionary<Guid, Registro> _documentos = new();
    private readonly object _trava = new();
    private int _ultimoNumero;

    private static readonly MedicamentoNaBusca[] Base =
    [
        new("dcb-0001", "Dipirona monoidratada", "500 mg, comprimido", "dipirona"),
        new("dcb-0002", "Dipirona monoidratada", "500 mg/mL, gotas", "dipirona"),
        new("dcb-0003", "Paracetamol", "750 mg, comprimido", "paracetamol"),
        new("dcb-0004", "Ibuprofeno", "600 mg, comprimido", "ibuprofeno"),
        new("dcb-0005", "Amoxicilina", "500 mg, cápsula", "amoxicilina"),
        new("dcb-0006", "Amoxicilina + clavulanato de potássio", "875 mg + 125 mg, comprimido", "amoxicilina"),
        new("dcb-0007", "Azitromicina", "500 mg, comprimido", "azitromicina"),
        new("dcb-0008", "Losartana potássica", "50 mg, comprimido", "losartana"),
        new("dcb-0009", "Hidroclorotiazida", "25 mg, comprimido", "hidroclorotiazida"),
        new("dcb-0010", "Metformina", "850 mg, comprimido", "metformina"),
        new("dcb-0011", "Omeprazol", "20 mg, cápsula", "omeprazol"),
        new("dcb-0012", "Loratadina", "10 mg, comprimido", "loratadina"),
        new("dcb-0013", "Prednisona", "20 mg, comprimido", "prednisona"),
        new("dcb-0014", "Ciclobenzaprina", "5 mg, comprimido", "ciclobenzaprina"),
        new("dcb-0015", "Sertralina", "50 mg, comprimido", "sertralina"),
        new("dcb-0016", "Diclofenaco de potássio", "50 mg, comprimido", "diclofenaco"),
    ];

    public IClinicoNaTela Servico(IServiceProvider sp) => new Servicos(this, sp.GetRequiredService<IConsultorioNaTela>(), sp.GetRequiredService<IUsuarioAtual>(),
        sp.GetRequiredService<IRelogio>(), sp.GetRequiredService<RecepcaoDaPrevia>());

    private static string SemAcento(string s)
    {
        var d = s.Normalize(NormalizationForm.FormD);
        var b = new StringBuilder(d.Length);
        foreach (var c in d.Where(c => CharUnicodeInfo.GetUnicodeCategory(c) != UnicodeCategory.NonSpacingMark)) b.Append(c);
        return b.ToString().ToLowerInvariant();
    }

    /// <summary>As alergias e problemas inventados só para o paciente da semente; quem foi cadastrado agora começa sem nenhum (B21).</summary>
    private List<AlergiaOuProblemaNaTela> DoPaciente(Guid pacienteId, DateTimeOffset agora, bool daSemente) => _problemas.GetOrAdd(pacienteId, _ => !daSemente ? [] :
    [
        new(Guid.NewGuid(), TipoDeProblema.Alergia, "Dipirona", GravidadeDaAlergia.Grave, SituacaoDoProblema.Ativo, "Dra. Lívia Moraes", agora.AddDays(-210), null, null, null),
        new(Guid.NewGuid(), TipoDeProblema.Problema, "Hipertensão arterial", null, SituacaoDoProblema.Ativo, "Dra. Lívia Moraes", agora.AddDays(-400), null, null, null,
            "I10", new DateOnly(agora.Year - 7, 3, 1), true),
        new(Guid.NewGuid(), TipoDeProblema.Alergia, "Amoxicilina", GravidadeDaAlergia.Leve, SituacaoDoProblema.RegistradoPorEngano, "Dr. Caio Prado", agora.AddDays(-90),
            "Dra. Lívia Moraes", agora.AddDays(-60), "Era intolerância gástrica, não alergia (conversa com a paciente)."),
        new(Guid.NewGuid(), TipoDeProblema.Problema, "Lombalgia aguda", null, SituacaoDoProblema.Resolvido, "Dra. Lívia Moraes", agora.AddDays(-150), "Dra. Lívia Moraes", agora.AddDays(-120), null),
    ]);

    private sealed class Servicos(ClinicoDaPrevia banco, IConsultorioNaTela consultorio, IUsuarioAtual usuario, IRelogio relogio, RecepcaoDaPrevia recepcao) : IClinicoNaTela
    {
        public Task<IReadOnlyList<AlergiaOuProblemaNaTela>> ProblemasAsync(Guid pacienteId, CancellationToken ct = default)
        {
            lock (banco._trava)
            {
                IReadOnlyList<AlergiaOuProblemaNaTela> l = banco.DoPaciente(pacienteId, relogio.Agora, !recepcao.CadastradoNaDemonstracao(pacienteId))
                    .OrderBy(p => p.Situacao).ThenBy(p => p.Tipo).ThenByDescending(p => p.RegistradoEm).ToList();
                return Task.FromResult(l);
            }
        }

        public Task<ResultadoDaAcao> AdicionarProblemaAsync(Guid pacienteId, AlergiaOuProblemaInformado informado, CancellationToken ct = default)
        {
            var descricao = informado.Descricao?.Trim();
            if (string.IsNullOrEmpty(descricao))
            {
                return Task.FromResult(ResultadoDaAcao.Recusado("Nada foi gravado.", new Dictionary<string, string>
                    { ["Descricao"] = informado.Tipo == TipoDeProblema.Alergia ? "Alergia a quê? Escreva o remédio, o alimento ou a substância." : "Qual problema? Escreva o nome." }));
            }

            lock (banco._trava)
            {
                var lista = banco.DoPaciente(pacienteId, relogio.Agora, !recepcao.CadastradoNaDemonstracao(pacienteId));
                if (lista.Any(p => p.Situacao == SituacaoDoProblema.Ativo && p.Tipo == informado.Tipo && SemAcento(p.Descricao) == SemAcento(descricao)))
                {
                    return Task.FromResult(ResultadoDaAcao.Recusado("Nada foi gravado.", new Dictionary<string, string> { ["Descricao"] = "Já está na lista, ativo." }));
                }

                string? cid;
                DateOnly? desde;
                try { (cid, desde) = ProblemaDoPaciente.ConferirDetalhes(informado.Tipo, informado.Cid, informado.Desde, informado.Acompanhar, DateOnly.FromDateTime(relogio.Agora.Date)); }
                catch (RegraVioladaException e)
                {
                    var campo = e.Campo is { Length: > 0 } c ? char.ToUpperInvariant(c[0]) + c[1..] : "Descricao";
                    return Task.FromResult(ResultadoDaAcao.Recusado("Nada foi gravado.", new Dictionary<string, string> { [campo] = e.Message }));
                }

                var id = Guid.NewGuid();
                lista.Add(new(id, informado.Tipo, descricao, informado.Tipo == TipoDeProblema.Alergia ? informado.Gravidade : null, SituacaoDoProblema.Ativo, usuario.Nome,
                    relogio.Agora, null, null, null, cid, desde, informado.Tipo == TipoDeProblema.Problema && informado.Acompanhar));
                return Task.FromResult(ResultadoDaAcao.Feito($"{RotulosDoClinico.Rotulo(informado.Tipo)} registrada.", id));
            }
        }

        private Task<ResultadoDaAcao> Mudar(Guid id, SituacaoDoProblema nova, string? motivo, string feito)
        {
            lock (banco._trava)
            {
                foreach (var lista in banco._problemas.Values)
                {
                    var i = lista.FindIndex(p => p.Id == id);
                    if (i < 0) continue;
                    if (lista[i].Situacao != SituacaoDoProblema.Ativo) return Task.FromResult(ResultadoDaAcao.Recusado("Só o que está ativo muda de situação."));
                    lista[i] = lista[i] with { Situacao = nova, AlteradoPor = usuario.Nome, AlteradoEm = relogio.Agora, MotivoDoEngano = motivo };
                    return Task.FromResult(ResultadoDaAcao.Feito(feito));
                }
            }

            return Task.FromResult(ResultadoDaAcao.Recusado("Não encontrei esse registro. Atualize a tela."));
        }

        public Task<ResultadoDaAcao> ResolverProblemaAsync(Guid problemaId, CancellationToken ct = default) =>
            Mudar(problemaId, SituacaoDoProblema.Resolvido, null, "Marcado como resolvido. Sai do alerta e fica no histórico.");

        public Task<ResultadoDaAcao> MarcarEnganoAsync(Guid problemaId, string? motivo, CancellationToken ct = default) =>
            string.IsNullOrWhiteSpace(motivo)
                ? Task.FromResult(ResultadoDaAcao.Recusado("Nada foi gravado.", new Dictionary<string, string> { ["Motivo"] = "Diga por que foi engano: fica na trilha." }))
                : Mudar(problemaId, SituacaoDoProblema.RegistradoPorEngano, motivo.Trim(), "Marcado como registrado por engano. Nada foi apagado.");

        public Task<IReadOnlyList<AlertaDeAlergia>> AlertasDeAlergiaAsync(Guid pacienteId, IReadOnlyList<string> itens, CancellationToken ct = default)
        {
            lock (banco._trava)
            {
                var alergias = banco.DoPaciente(pacienteId, relogio.Agora, !recepcao.CadastradoNaDemonstracao(pacienteId)).Where(p => p.Tipo == TipoDeProblema.Alergia && p.Situacao == SituacaoDoProblema.Ativo).ToList();
                var alertas = new List<AlertaDeAlergia>();
                for (var i = 0; i < itens.Count; i++)
                {
                    var item = SemAcento(itens[i]);
                    foreach (var a in alergias.Where(a => item.Contains(SemAcento(a.Descricao), StringComparison.Ordinal)))
                    {
                        alertas.Add(new AlertaDeAlergia(i, itens[i], a.Id, a.Descricao, a.Gravidade));
                    }
                }

                return Task.FromResult<IReadOnlyList<AlertaDeAlergia>>(alertas);
            }
        }

        public Task<IReadOnlyList<MedicamentoNaBusca>> BuscarMedicamentosAsync(string? termo, int limite = 8, CancellationToken ct = default)
        {
            var t = SemAcento(termo?.Trim() ?? string.Empty);
            IReadOnlyList<MedicamentoNaBusca> r = t.Length < 2
                ? []
                : Base.Where(m => SemAcento(m.Nome).Contains(t, StringComparison.Ordinal) || SemAcento(m.PrincipioAtivo ?? string.Empty).Contains(t, StringComparison.Ordinal))
                    .Take(limite).ToList();
            return Task.FromResult(r);
        }

        public async Task<IReadOnlyList<DocumentoNaCentral>> DocumentosAsync(Guid pacienteId, CancellationToken ct = default)
        {
            var historico = await consultorio.HistoricoAsync(pacienteId, ct);
            if (historico is not { Prontuario: true }) return [];
            lock (banco._trava)
            {
                foreach (var item in historico.Itens.OrderBy(i => i.Em))
                {
                    TipoNaCentral? tipo = item.Tipo switch
                    {
                        TipoNoHistorico.Prescricao => TipoNaCentral.Receita,
                        TipoNoHistorico.Atestado => TipoNaCentral.Atestado,
                        TipoNoHistorico.PedidoDeExame => TipoNaCentral.PedidoDeExame,
                        TipoNoHistorico.Documento when item.Titulo.Contains("ncaminhamento", StringComparison.Ordinal) => TipoNaCentral.Encaminhamento,
                        TipoNoHistorico.Documento when item.Titulo.Contains("ermo", StringComparison.Ordinal) => TipoNaCentral.TermoDeConsentimento,
                        TipoNoHistorico.Documento when item.Titulo.Contains("ontrole", StringComparison.Ordinal) => TipoNaCentral.ReceitaDeControleEspecial,
                        TipoNoHistorico.Documento => TipoNaCentral.Laudo,
                        _ => null,
                    };
                    if (tipo is not { } tp || banco._documentos.ContainsKey(item.Id)) continue;
                    var numero = ++banco._ultimoNumero;
                    // O mesmo formato do núcleo (XXXX-XXXX, sem letras que se confundem), fixo pelo id para a prévia repetir igual.
                    var codigo = CodigoDaPrevia(item.Id);
                    var doc = new DocumentoNaCentral(item.Id, tp, item.Titulo, $"{item.Em:yyyy}/{numero:0000}", codigo, pacienteId, historico.Paciente, item.Autor, item.Em,
                        SituacaoNaCentral.Valido, null, null, null, 0, item.Id, item.AtendimentoId);
                    var conteudo = string.Join("\n", new[] { $"{RotulosDoClinico.Rotulo(tp)} nº {doc.Numero}", item.Titulo, item.Detalhe }.Where(x => !string.IsNullOrWhiteSpace(x)));
                    banco._documentos[item.Id] = new Registro(doc, conteudo);
                }

                var docs = banco._documentos.Values.Where(r => r.Doc.PacienteId == pacienteId).Select(r => r.Doc).OrderByDescending(d => d.EmitidoEm).ToList();
                // v119: o "Corrigir" só para quem atende (a prévia não tem central em banco; a regra fina é a do núcleo).
                var corrige = usuario.Pode(PermissoesDoConsultorio.Atender);
                return docs.Select(d => d with { Corrige = corrige && d.Situacao == SituacaoNaCentral.Valido && d.Tipo != TipoNaCentral.DeclaracaoDeComparecimento }).ToList();
            }
        }

        /// <summary>A cópia na prévia: montada do histórico da prévia (a evolução vem pelo trecho), das alergias ativas e dos documentos.</summary>
        public async Task<CopiaNaTela> CopiaDoProntuarioAsync(Guid pacienteId, CancellationToken ct = default)
        {
            var historico = await consultorio.HistoricoAsync(pacienteId, ct);
            if (historico is not { Prontuario: true })
            {
                return new CopiaNaTela(ResultadoDaAcao.Recusado("Só quem lê o prontuário gera a cópia; peça a um profissional da clínica."), null);
            }

            var atendimentos = historico.Itens.Where(i => i.Tipo == TipoNoHistorico.Atendimento).OrderBy(i => i.Em)
                .Select(i => new AtendimentoNaCopia(i.Em, i.Titulo, i.Autor, null, null, i.Detalhe, null, true, [])).ToList();
            var documentos = historico.Itens.Where(i => i.Tipo is not (TipoNoHistorico.Atendimento or TipoNoHistorico.Evolucao)).OrderBy(i => i.Em)
                .Select(i => new DocumentoNaCopia(i.Em, i.Tipo switch
                {
                    TipoNoHistorico.Prescricao => "Receita",
                    TipoNoHistorico.Atestado => "Atestado",
                    TipoNoHistorico.PedidoDeExame => "Pedido de exame",
                    TipoNoHistorico.Adendo => "Adendo",
                    TipoNoHistorico.Anexo => "Anexo",
                    _ => "Documento",
                }, i.Detalhe is { } d ? $"{i.Titulo} · {d}" : i.Titulo, i.Autor)).ToList();
            List<string> alergias;
            lock (banco._trava)
            {
                alergias = banco.DoPaciente(pacienteId, relogio.Agora, !recepcao.CadastradoNaDemonstracao(pacienteId)).Where(p => p.Tipo == TipoDeProblema.Alergia && p.Situacao == SituacaoDoProblema.Ativo).Select(p => p.Descricao).ToList();
            }

            var copia = new CopiaDoProntuario(pacienteId, historico.Paciente, null, relogio.Agora, usuario.Nome, alergias, historico.Resumo?.MedicamentosEmUso,
                atendimentos, documentos);
            return new CopiaNaTela(ResultadoDaAcao.Feito("Cópia do prontuário pronta para imprimir.", pacienteId), copia);
        }

        public Task<SegundaViaNaTela> SegundaViaAsync(Guid documentoId, CancellationToken ct = default)
        {
            lock (banco._trava)
            {
                if (!banco._documentos.TryGetValue(documentoId, out var r))
                {
                    return Task.FromResult(new SegundaViaNaTela(ResultadoDaAcao.Recusado("Não encontrei esse documento. Atualize a tela."), null));
                }

                if (r.Doc.Situacao == SituacaoNaCentral.Cancelado)
                {
                    return Task.FromResult(new SegundaViaNaTela(ResultadoDaAcao.Recusado("Documento cancelado não tem 2ª via."), null));
                }

                var novo = r with { Doc = r.Doc with { SegundasVias = r.Doc.SegundasVias + 1 } };
                banco._documentos[documentoId] = novo;
                return Task.FromResult(new SegundaViaNaTela(ResultadoDaAcao.Feito("2ª via pronta para imprimir.", documentoId), new SegundaVia(novo.Doc, novo.Conteudo)));
            }
        }

        public Task<ResultadoDaAcao> CancelarDocumentoAsync(Guid documentoId, string? motivo, CancellationToken ct = default)
        {
            if (string.IsNullOrWhiteSpace(motivo))
            {
                return Task.FromResult(ResultadoDaAcao.Recusado("Nada foi cancelado.", new Dictionary<string, string> { ["Motivo"] = "Diga o motivo: fica no documento e na conferência." }));
            }

            lock (banco._trava)
            {
                if (!banco._documentos.TryGetValue(documentoId, out var r)) return Task.FromResult(ResultadoDaAcao.Recusado("Não encontrei esse documento. Atualize a tela."));
                if (r.Doc.Situacao == SituacaoNaCentral.Cancelado) return Task.FromResult(ResultadoDaAcao.Recusado("Este documento já está cancelado."));
                banco._documentos[documentoId] = r with
                {
                    Doc = r.Doc with { Situacao = SituacaoNaCentral.Cancelado, CanceladoEm = relogio.Agora, CanceladoPor = usuario.Nome, MotivoDoCancelamento = motivo.Trim() },
                };
                return Task.FromResult(ResultadoDaAcao.Feito("Documento cancelado. Quem conferir o código vê que foi cancelado."));
            }
        }

        public Task<ConferenciaDoDocumento?> ConferirAsync(string? codigo, CancellationToken ct = default)
        {
            var c = CDML.Dominio.Consultorio.DocumentoNaCentralDeDocumentos.CodigoLimpo(codigo);
            if (string.IsNullOrEmpty(c)) return Task.FromResult<ConferenciaDoDocumento?>(null);
            lock (banco._trava)
            {
                var d = banco._documentos.Values.Select(r => r.Doc).FirstOrDefault(d => d.Codigo == c);
                if (d is null) return Task.FromResult<ConferenciaDoDocumento?>(null);
                var iniciais = string.Concat(d.Paciente.Split(' ', StringSplitOptions.RemoveEmptyEntries).Where(p => p.Length > 2).Select(p => $"{char.ToUpperInvariant(p[0])}."));
                return Task.FromResult<ConferenciaDoDocumento?>(new ConferenciaDoDocumento(d.Tipo, d.Titulo, d.Numero, DateOnly.FromDateTime(d.EmitidoEm.Date), d.Profissional, iniciais,
                    d.Situacao, d.CanceladoEm is { } x ? DateOnly.FromDateTime(x.Date) : null, d.SubstituidoPorNumero));
            }
        }

        // O registro de leituras da prévia: dois pacientes e três usuários fictícios, nos últimos dias.
        private static readonly (Guid Id, string Nome)[] Usuarios =
            [(new("0b5c1d7e-1111-4a1a-9a1a-000000000001"), "Dra. Lívia Moraes"), (new("0b5c1d7e-1111-4a1a-9a1a-000000000002"), "Dr. Caio Prado"),
             (new("0b5c1d7e-1111-4a1a-9a1a-000000000003"), "Renata Alves (gerente)")];

        private static readonly (Guid Id, string Nome)[] Pacientes =
            [(new("0b5c1d7e-2222-4a1a-9a1a-000000000001"), "Marina Costa Ribeiro"), (new("0b5c1d7e-2222-4a1a-9a1a-000000000002"), "José Almeida Neto"),
             (new("0b5c1d7e-2222-4a1a-9a1a-000000000003"), "Helena Duarte")];

        public Task<IReadOnlyList<LeituraDoProntuarioNaTela>> LeiturasAsync(FiltroDeLeituras filtro, CancellationToken ct = default)
        {
            var hoje = relogio.Agora;
            var todas = new List<LeituraDoProntuarioNaTela>();
            var onde = new[] { OndeFoiLido.Atendimento, OndeFoiLido.Historico, OndeFoiLido.Documento, OndeFoiLido.AlergiasEProblemas, OndeFoiLido.Anexo };
            for (var i = 0; i < 18; i++)
            {
                var u = Usuarios[i % 3 == 2 && i % 2 == 0 ? 2 : i % 2];
                var p = Pacientes[i % 3];
                var o = onde[i % onde.Length];
                var quando = hoje.AddHours(-(i * 7 + 1)).AddMinutes(-(i * 13 % 50));
                todas.Add(new LeituraDoProntuarioNaTela(new Guid(i + 1, 0, 0, new byte[8]), quando, u.Id, u.Nome, p.Id, p.Nome, o,
                    o switch { OndeFoiLido.Documento => "Receita 2026/0012", OndeFoiLido.Anexo => "Hemograma.pdf", _ => null }));
            }

            IReadOnlyList<LeituraDoProntuarioNaTela> r = todas
                .Where(l => DateOnly.FromDateTime(l.Quando.Date) >= filtro.De && DateOnly.FromDateTime(l.Quando.Date) <= filtro.Ate)
                .Where(l => filtro.PacienteId is null || l.PacienteId == filtro.PacienteId)
                .Where(l => filtro.UsuarioId is null || l.UsuarioId == filtro.UsuarioId)
                .OrderByDescending(l => l.Quando).ToList();
            return Task.FromResult(r);
        }
    }

    /// <summary>Um código de conferência fixo por id, no formato do núcleo (XXXX-XXXX).</summary>
    private static string CodigoDaPrevia(Guid id)
    {
        const string Alfabeto = "ABCDEFGHJKLMNPQRSTUVWXYZ23456789";
        var b = id.ToByteArray();
        var c = Enumerable.Range(0, 8).Select(i => Alfabeto[b[i] % Alfabeto.Length]).ToArray();
        return $"{new string(c, 0, 4)}-{new string(c, 4, 4)}";
    }
}
