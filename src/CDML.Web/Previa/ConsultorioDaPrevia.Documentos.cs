using System.Collections.Concurrent;
using CDML.Aplicacao.Consultorio;
using CDML.Aplicacao.Portas;
using CDML.Aplicacao.Recepcao;
using CDML.Dominio.Consultorio;
using CDML.Dominio.Financeiro;
using CDML.Web.Contratos;

namespace CDML.Web.Previa;

/// <summary>
/// Consultório v8 na prévia: documentos, fichas estruturadas, textos prontos e CIDs favoritos, em memória, com as regras do
/// domínio (DocumentoClinico.Conferir, ModeloDeFicha, ModeloDeTexto, CidFavorito, FichaPreenchida.Normalizar). Dados fictícios.
/// </summary>
public sealed partial class ConsultorioDaPrevia
{
    /// <summary>A profissional ligada à pessoa da prévia (Dra. Lívia Moraes) e um colega da mesma especialidade.</summary>
    internal static readonly Guid ProfissionalDaPrevia = new("5e0c1d2a-7b3f-4c11-9a62-0b7e1f3a8d41");

    /// <summary>O nome do colega da prévia que compartilhou um modelo da evolução com a clínica (fictício).</summary>
    internal const string NomeDoColegaDaPrevia = "Dr. Caio Bittencourt";

    /// <summary>O id do colega da prévia (dono dos modelos e kits compartilhados com a clínica).</summary>
    internal static Guid ColegaIdDaPrevia => ColegaDaPrevia;
    internal static readonly Guid ColegaDaPrevia = new("a3f1c2d4-5e6f-4a7b-8c9d-0e1f2a3b4c5d");
    private const string EspecialidadeDaPrevia = "Clínica geral";

    internal sealed record DocumentoGuardado(DocumentoClinicoNaTela Dados, Guid PacienteId);

    internal sealed record FichaGuardada(FichaPreenchidaNaTela Dados, Guid AtendimentoId);

    internal readonly ConcurrentDictionary<Guid, DocumentoGuardado> Documentos = new();
    internal readonly ConcurrentDictionary<Guid, ModeloDeFicha> ModelosDeFicha = new();
    internal readonly ConcurrentDictionary<Guid, ModeloDeTexto> Textos = new();
    internal readonly ConcurrentDictionary<Guid, CidFavorito> Cids = new();
    internal readonly ConcurrentDictionary<(Guid, UsoDoModeloDeFicha), FichaGuardada> Fichas = new();
    private int _semeado;

    public IDocumentosNaTela Documentacao(IServiceProvider sp) => new Docs(this,
        sp.GetRequiredService<IAgendaNaTela>(), sp.GetRequiredService<IPacientesNaTela>(), sp.GetRequiredService<IUsuarioAtual>(), sp.GetRequiredService<IRelogio>(),
        sp.GetRequiredService<RecepcaoDaPrevia>(), sp);

    /// <summary>
    /// Um registro importado do sistema anterior (Amplimed), fictício, só para um paciente da prévia: para a folha do importado
    /// abrir pelo histórico, como na clínica depois da importação.
    /// </summary>
    internal readonly ConcurrentDictionary<Guid, DocumentoImportadoNaTela> Importados = new();
    private const string PacienteComImportado = "José Roberto Alves";

    internal DocumentoImportadoNaTela? Importado(Guid id) => Importados.Values.FirstOrDefault(d => d.Id == id);

    private DocumentoImportadoNaTela? ImportadoDoPaciente(Guid pacienteId)
    {
        if (Atendimentos.Values.FirstOrDefault(r => r.PacienteId == pacienteId) is not { Paciente: PacienteComImportado } r) return null;
        return Importados.GetOrAdd(pacienteId, _ => new DocumentoImportadoNaTela(Guid.NewGuid(), pacienteId, r.Paciente, r.Idade,
            TipoDeDocumentoImportado.Documento, "Atestado",
            "Atesto, para os devidos fins, que o paciente esteve sob meus cuidados nesta data, necessitando de 2 (dois) dias de afastamento de suas atividades.",
            new DateTimeOffset(2025, 8, 14, 10, 20, 0, TimeSpan.FromHours(-3)), "Dr. Henrique Prado", "Importado da Amplimed"));
    }

    /// <summary>Os documentos e as fichas no histórico do paciente (a mesma forma do motor).</summary>
    internal IEnumerable<ItemDoHistorico> ItensDosDocumentos(Guid pacienteId)
    {
        if (ImportadoDoPaciente(pacienteId) is { } imp)
            yield return new ItemDoHistorico(TipoNoHistorico.DocumentoImportado, imp.Id, null, imp.Em, $"{imp.Titulo} · {imp.Selo}", imp.Texto, imp.Profissional);

        foreach (var d in Documentos.Values.Where(d => d.PacienteId == pacienteId).Select(d => d.Dados))
        {
            var detalhe = d.Tipo == TipoDeDocumentoClinico.ReceitaDeControleEspecial ? string.Join(" · ", d.Itens) : d.Texto;
            yield return new ItemDoHistorico(TipoNoHistorico.Documento, d.Id, d.AtendimentoId, d.EmitidoEm, RotulosDosDocumentos.TituloNoHistorico(d.Tipo, d.Titulo, d.Itens.Count),
                detalhe, d.Profissional);
        }

        foreach (var f in Fichas.Values.Where(f => Atendimentos.TryGetValue(f.AtendimentoId, out var r) && r.PacienteId == pacienteId))
        {
            var r = Atendimentos[f.AtendimentoId];
            yield return new ItemDoHistorico(TipoNoHistorico.Ficha, f.Dados.Id, f.AtendimentoId, f.Dados.AlteradaEm, $"{RotulosDosDocumentos.Rotulo(f.Dados.Uso)} · {f.Dados.Modelo}",
                f.Dados.Resumo, r.Profissional);
        }
    }

    /// <summary>Os modelos, as frases e os CIDs de partida da Dra. Lívia (uma vez por prévia).</summary>
    private void SemearModelos(DateTimeOffset agora)
    {
        if (Interlocked.Exchange(ref _semeado, 1) == 1) return;
        foreach (var m in new[]
        {
            ModeloDeFicha.Criar(ProfissionalDaPrevia, UsoDoModeloDeFicha.Anamnese, "Primeira consulta", null,
            [
                ("Há quanto tempo?", TipoDeCampo.Texto, null), ("Fuma?", TipoDeCampo.SimNao, null), ("Bebe?", TipoDeCampo.SimNao, null),
                ("Hipertenso?", TipoDeCampo.SimNao, null), ("Diabético?", TipoDeCampo.SimNao, null), ("Glicemia capilar", TipoDeCampo.Numero, "mg/dL"),
            ], agora.AddDays(-20)),
            ModeloDeFicha.Criar(ProfissionalDaPrevia, UsoDoModeloDeFicha.Evolucao, "Retorno de lombalgia", null,
            [
                ("Dor de 0 a 10", TipoDeCampo.Numero, null), ("Melhorou com o remédio?", TipoDeCampo.SimNao, null),
                ("Faz os exercícios?", TipoDeCampo.SimNao, null), ("Conduta", TipoDeCampo.Texto, null),
            ], agora.AddDays(-12)),
            ModeloDeFicha.Criar(ColegaDaPrevia, UsoDoModeloDeFicha.Anamnese, "Check-up adulto", EspecialidadeDaPrevia,
            [
                ("Atividade física por semana", TipoDeCampo.Texto, null), ("Vacinas em dia?", TipoDeCampo.SimNao, null),
                ("Circunferência abdominal", TipoDeCampo.Numero, "cm"),
            ], agora.AddDays(-40)),
        })
        {
            ModelosDeFicha[m.Id] = m;
        }

        foreach (var t in new[]
        {
            ModeloDeTexto.Criar(ProfissionalDaPrevia, TipoDeModeloDeTexto.Laudo, "Relatório para o trabalho",
                "Paciente em acompanhamento nesta clínica por dor lombar mecânica, em tratamento clínico e fisioterapia. Apto às atividades, evitando carregar peso acima de 10 kg por 30 dias.", agora),
            ModeloDeTexto.Criar(ProfissionalDaPrevia, TipoDeModeloDeTexto.Encaminhamento, "Ortopedia por lombalgia",
                "Encaminho para avaliação de lombalgia há mais de 6 semanas, sem melhora com analgesia e fisioterapia. Sem sinais de alarme.", agora),
            ModeloDeTexto.Criar(ProfissionalDaPrevia, TipoDeModeloDeTexto.TermoDeConsentimento, "Infiltração no joelho",
                "Eu, {paciente}, autorizo {profissional} a realizar infiltração no joelho em {data}. Fui informado(a) do objetivo, dos riscos (dor no local, infecção, reação ao medicamento) e das alternativas, e tive minhas dúvidas respondidas.", agora),
            ModeloDeTexto.Criar(ProfissionalDaPrevia, TipoDeModeloDeTexto.FraseDaEvolucao, null, "Exame físico sem alterações.", agora),
            ModeloDeTexto.Criar(ProfissionalDaPrevia, TipoDeModeloDeTexto.FraseDaEvolucao, "Sinais de alarme", "Orientado sobre sinais de alarme; retorno antes se piorar.", agora),
            ModeloDeTexto.Criar(ProfissionalDaPrevia, TipoDeModeloDeTexto.FraseDaEvolucao, "Retorno 30 dias", "Retorno em 30 dias com os exames.", agora),
            // Os modelos da evolução (dono, 22/11/2026): um da própria médica e um do colega, compartilhado com a clínica.
            ModeloDeTexto.Criar(ProfissionalDaPrevia, TipoDeModeloDeTexto.ModeloDaEvolucao, "Consulta de rotina",
                "Queixa: ___\nExame físico: ___\nPA: ___ mmHg · FC: ___ bpm\nConduta: ___\nRetorno: ___", agora),
            Compartilhado(ModeloDeTexto.Criar(ColegaDaPrevia, TipoDeModeloDeTexto.ModeloDaEvolucao, "Retorno de hipertensão",
                "Em uso de: ___\nAdesão ao tratamento: ___\nPA hoje: ___ mmHg\nExames trazidos: ___\nConduta: manter / ajustar ___", agora), agora),
        })
        {
            Textos[t.Id] = t;
        }

        foreach (var c in new[] { ("M54.5", "Dor lombar baixa"), ("J06.9", "Infecção das vias aéreas superiores"), ("I10", "Hipertensão essencial"), ("J30.4", "Rinite alérgica") })
        {
            var f = CidFavorito.Criar(ProfissionalDaPrevia, c.Item1, c.Item2, agora);
            Cids[f.Id] = f;
        }
    }

    private sealed partial class Docs(ConsultorioDaPrevia banco, IAgendaNaTela agenda, IPacientesNaTela pacientes, IUsuarioAtual usuario, IRelogio relogio,
        RecepcaoDaPrevia recepcao, IServiceProvider sp) : IDocumentosNaTela
    {
        /// <summary>Com quem assina escolhido (documentos profissionais): o Master em nome de um profissional; controle especial, nunca.</summary>
        public async Task<DocumentoEmitido> EmitirSemAtendimentoAsync(Guid pacienteId, DocumentoInformado documento, Guid? assinanteId, CancellationToken ct = default)
        {
            if (Atende || assinanteId is null) return await EmitirSemAtendimentoAsync(pacienteId, documento, ct);
            if (RecusaDaCorrecao() is { } recusa) return new DocumentoEmitido(recusa, null);
            if (!usuario.Pode(PermissoesDoConsultorio.EmitirEmNome) || !usuario.Pode(PermissoesDoConsultorio.Atender))
                return new DocumentoEmitido(ResultadoDaAcao.Recusado("Emitir em nome de um profissional é do Master (ou de quem ele autorizar)."), null);
            if (documento.Tipo == TipoDeDocumentoClinico.ReceitaDeControleEspecial)
                return new DocumentoEmitido(ResultadoDaAcao.Recusado("Nada foi gravado. Corrija o campo marcado.",
                    new Dictionary<string, string> { ["Tipo"] = RotulosDosDocumentos.ControleEspecialSoDoPrescritor }), null);
            if (recepcao.AssinanteDaPrevia(sp, assinanteId.Value) is not { } assinante)
                return new DocumentoEmitido(ResultadoDaAcao.Recusado("Nada foi gravado. Corrija o campo marcado.",
                    new Dictionary<string, string> { ["Assinante"] = "Escolha quem assina: um profissional ativo e com registro no conselho." }), null);
            if (recepcao.NomeDoPaciente(sp, pacienteId) is not { } nome)
                return new DocumentoEmitido(ResultadoDaAcao.Recusado("Nada foi gravado. Corrija o campo marcado.",
                    new Dictionary<string, string> { ["Paciente"] = "Escolha o paciente: busque pelo nome ou cadastre na hora." }), null);
            var r = banco.AbrirSemAtendimento(pacienteId, nome, assinante, relogio.Hoje, emNome: true);
            r.Idade = await recepcao.IdadeNaPreviaAsync(sp, pacienteId, ct);
            var feito = await EmitirNoAtendimentoAsync(r.Id, documento, ct);
            banco.FecharSemAtendimento(r, feito.Documento?.Id, relogio.Agora);
            if (feito.Documento is not { } d) return feito;
            var sem = d with { AtendimentoId = null };
            banco.Documentos[d.Id] = new DocumentoGuardado(sem, pacienteId);
            recepcao.RegistrarEmNomeNaPrevia(sp, RotulosDosDocumentos.ParaCentral(d.Tipo), d.Id, pacienteId, d.Titulo, assinanteId.Value, usuario.Nome);
            AplicarCorrecao(sem, pacienteId);
            return new DocumentoEmitido(feito.Resultado, sem);
        }

        public async Task<DocumentoEmitido> EmitirSemAtendimentoAsync(Guid pacienteId, DocumentoInformado documento, CancellationToken ct = default)
        {
            if (!Atende) return new DocumentoEmitido(ResultadoDaAcao.Recusado("Só o profissional de saúde ligado a este usuário emite documento."), null);
            if (RecusaDaCorrecao() is { } recusa) return new DocumentoEmitido(recusa, null);
            if (recepcao.NomeDoPaciente(sp, pacienteId) is not { } nome)
            {
                return new DocumentoEmitido(ResultadoDaAcao.Recusado("Nada foi gravado. Corrija o campo marcado.",
                    new Dictionary<string, string> { ["Paciente"] = "Escolha o paciente: busque pelo nome ou cadastre na hora." }), null);
            }

            var minha = await agenda.MinhaAgendaAsync(relogio.Hoje, ct);
            var r = banco.AbrirSemAtendimento(pacienteId, nome, minha.Profissional ?? "Dra. Lívia Moraes", relogio.Hoje);
            r.Idade = await recepcao.IdadeNaPreviaAsync(sp, pacienteId, ct);
            var feito = await EmitirNoAtendimentoAsync(r.Id, documento, ct);
            banco.FecharSemAtendimento(r, feito.Documento?.Id, relogio.Agora);
            if (feito.Documento is not { } d) return feito;
            // Como no motor: o documento sem atendimento não aponta para atendimento nenhum.
            var sem = d with { AtendimentoId = null };
            banco.Documentos[d.Id] = new DocumentoGuardado(sem, pacienteId);
            AplicarCorrecao(sem, pacienteId);
            return new DocumentoEmitido(feito.Resultado, sem);
        }

        /// <summary>A clínica da prévia (fictícia; o CNPJ entra pela configuração na instalação).</summary>
        private static readonly ClinicaNoDocumento Clinica = new("Centro Médico Lagomar (prévia)", "Rua das Acácias, 120 · Centro", "(21) 3000-0000", null,
            "Cidade Fictícia", "RJ");

        public Task<ClinicaNoDocumento> ClinicaAsync(CancellationToken ct = default) => Task.FromResult(Clinica);

        private bool Atende => usuario.Pode(PermissoesDoConsultorio.Atender) && !usuario.Pode(PermissoesDoConsultorio.VerTodos);

        private async Task<bool> LeAsync(CancellationToken ct) =>
            usuario.Pode(PermissoesDoConsultorio.VerProntuario) && (await agenda.MinhaAgendaAsync(relogio.Hoje, ct)).Ligado;

        private List<ModeloDeFichaNaTela> Modelos() =>
            banco.ModelosDeFicha.Values.Where(m => m.ServePara(ProfissionalDaPrevia, EspecialidadeDaPrevia))
                .OrderByDescending(m => m.ProfissionalId == ProfissionalDaPrevia).ThenByDescending(m => m.AlteradoEm)
                .Select(m => new ModeloDeFichaNaTela(m.Id, m.Uso, m.Nome, m.Especialidade, m.ProfissionalId == ProfissionalDaPrevia,
                    m.Campos.Select(c => new CampoNaTela(c.Rotulo, c.Tipo, c.Unidade)).ToList()))
                .ToList();

        private List<ModeloDeTextoNaTela> TextosAtivos() =>
            banco.Textos.Values.Where(t => t.Ativo && t.ProfissionalId == ProfissionalDaPrevia).OrderBy(t => t.Tipo).ThenBy(t => t.Nome)
                .Select(t => new ModeloDeTextoNaTela(t.Id, t.Tipo, t.Nome, t.Texto, t.Compartilhado)).Concat(TextosDaClinica()).ToList();

        private List<CidFavoritoNaTela> CidsDela() =>
            banco.Cids.Values.OrderBy(c => c.Cid, StringComparer.Ordinal).Select(c => new CidFavoritoNaTela(c.Id, c.Cid, c.Descricao)).ToList();

        public async Task<ExtrasDoAtendimento?> ExtrasAsync(Guid atendimentoId, CancellationToken ct = default)
        {
            banco.SemearModelos(relogio.Agora);
            if (!await LeAsync(ct) || !banco.Atendimentos.TryGetValue(atendimentoId, out var r)) return null;
            var (modelos, sugerido) = CDML.Aplicacao.Consultorio.Modelos.CatalogoDeModelosDeEvolucao.Padrao.Juntar(Modelos(),
                Modelos().GroupBy(m => m.Uso).ToDictionary(g => g.Key, g => (g.FirstOrDefault(m => m.Meu) ?? g.First()).Id), EspecialidadeDaPrevia);
            var ultima = banco.Atendimentos.Values.Where(x => x.PacienteId == r.PacienteId && x.Id != r.Id)
                .SelectMany(x => x.Prescricoes).OrderByDescending(p => p.EmitidaEm).FirstOrDefault();
            // v119 (revisão da Qualidade): cada documento com a situação da central fictícia, como o motor (ConsultasDosDocumentos).
            var clinico = sp.GetRequiredService<ClinicoDaPrevia>();
            var corrige = sp.GetRequiredService<IDocumentosProfissionais>() as DocumentosProfissionaisDaPrevia;
            return new ExtrasDoAtendimento(r.Id,
                banco.Documentos.Values.Where(d => d.Dados.AtendimentoId == r.Id).Select(d => d.Dados).OrderBy(d => d.EmitidoEm)
                    .Select(d => d with
                    {
                        Cancelado = clinico.CanceladoNaPrevia(d.Id),
                        SubstituidoPorNumero = clinico.SubstituidoNaPrevia(d.Id),
                        Corrige = RotulosDosDocumentos.ParaCentral(d.Tipo) != TipoNaCentral.DeclaracaoDeComparecimento && corrige?.PodeCorrigirNaPrevia(d) == true,
                    }).ToList(),
                TextosAtivos(), modelos, sugerido,
                banco.Fichas.Values.Where(f => f.AtendimentoId == r.Id).Select(f => f.Dados).ToList(), CidsDela(),
                ultima is null ? null : new ReceitaAnterior(ultima.Id, ultima.Itens, ultima.Orientacoes, ultima.Profissional, ultima.EmitidaEm),
                null, EspecialidadeDaPrevia);
        }

        public async Task<DocumentoEmitido> EmitirAsync(Guid atendimentoId, DocumentoInformado documento, CancellationToken ct = default)
        {
            if (RecusaDaCorrecao() is { } recusa) return new DocumentoEmitido(recusa, null);
            var feito = await EmitirNoAtendimentoAsync(atendimentoId, documento, ct);
            if (feito.Documento is { } d && banco.Documentos.TryGetValue(d.Id, out var g)) AplicarCorrecao(d, g.PacienteId);
            return feito;
        }

        /// <summary>
        /// v119 ("Corrigir") na prévia: antes de emitir, o documento a corrigir precisa estar válido na central fictícia; nada é gravado
        /// se não estiver. O motor faz o mesmo na gravação (BaseDoConsultorio.RegistrarNaCentralAsync).
        /// </summary>
        private ResultadoDaAcao? RecusaDaCorrecao() =>
            CDML.Aplicacao.Consultorio.CorrecaoDoDocumento.EmCurso is { } c && sp.GetRequiredService<ClinicoDaPrevia>().FraseSeNaoCorrige(c.AntigoId) is { } frase
                ? ResultadoDaAcao.Recusado(frase)
                : null;

        /// <summary>Depois de emitir sob a correção: o antigo fica cancelado e aponta para o novo, na central fictícia.</summary>
        private void AplicarCorrecao(DocumentoClinicoNaTela d, Guid pacienteId)
        {
            if (CDML.Aplicacao.Consultorio.CorrecaoDoDocumento.EmCurso is not { } c) return;
            var detalhe = d.Tipo == TipoDeDocumentoClinico.ReceitaDeControleEspecial ? string.Join(" · ", d.Itens) : d.Texto;
            sp.GetRequiredService<ClinicoDaPrevia>().SubstituirNaPrevia(c.AntigoId, d.Id, RotulosDosDocumentos.ParaCentral(d.Tipo),
                RotulosDosDocumentos.TituloNoHistorico(d.Tipo, d.Titulo, d.Itens.Count), detalhe, pacienteId, d.Paciente, d.Profissional, d.EmitidoEm, d.AtendimentoId,
                c.Motivo, usuario.Nome, relogio.Agora);
        }

        private async Task<DocumentoEmitido> EmitirNoAtendimentoAsync(Guid atendimentoId, DocumentoInformado documento, CancellationToken ct)
        {
            if (!banco.Atendimentos.TryGetValue(atendimentoId, out var r) || (!Atende && !r.EmNome)) return new DocumentoEmitido(ResultadoDaAcao.Recusado("Atendimento não encontrado."), null);
            try
            {
                var texto = documento.Texto;
                var nome = documento.Titulo;
                if (documento.ModeloId is { } mid && banco.Textos.TryGetValue(mid, out var modelo))
                {
                    texto = string.IsNullOrWhiteSpace(texto) ? modelo.Texto : texto;
                    nome = string.IsNullOrWhiteSpace(nome) && documento.Tipo == TipoDeDocumentoClinico.TermoDeConsentimento ? ModeloDeTexto.TituloDoTermo(modelo.Nome) : nome;
                    nome = string.IsNullOrWhiteSpace(nome) && documento.Tipo == TipoDeDocumentoClinico.Laudo ? modelo.Nome : nome; // v107, como o motor
                }

                // Como o núcleo (B54 e documentos profissionais, 26/11/2026): os marcadores se trocam em todo documento, com a ficha do
                // paciente (o mesmo FichaNoDocumento.Valores + MarcadoresDoDocumento.Preencher da emissão de verdade); o que falta some do texto (dono, 27/11: nenhuma chave nem "[falta" em tela).
                var profissionais = recepcao.DocumentosProfissionais(sp);
                if (texto is not null && texto.Contains('{', StringComparison.Ordinal))
                {
                    var dadosDaFicha = await profissionais.FichaAsync(r.PacienteId, null, ct);
                    var valores = dadosDaFicha?.Valores(r.Profissional, r.Data, documento.CidAutorizadoPeloPaciente ? documento.Cid : null)
                        ?? new Dictionary<string, string?>(StringComparer.Ordinal) { [MarcadoresDoDocumento.Profissional] = r.Profissional };
                    texto = MarcadoresDoDocumento.Preencher(texto, valores).Texto;
                }

                // O carimbo de quem assina, como a lista de assinantes mostra (conselho e especialidade do cadastro fictício).
                var quem = (await profissionais.AssinantesAsync(r.PacienteId, ct)).Assinantes.FirstOrDefault(a => a.Nome == r.Profissional);

                var (titulo, t, esp, cid, itens) = DocumentoClinico.Conferir(documento.Tipo, nome, texto, documento.Especialidade, documento.Cid,
                    documento.CidAutorizadoPeloPaciente, documento.Itens);
                var id = Guid.NewGuid();
                FichaDoPaciente? ficha;
                try { ficha = await pacientes.ObterAsync(r.PacienteId, ct); }
                catch (UnauthorizedAccessException) { ficha = null; } // o profissional não tem Recepcao.Ver: o documento sai sem o CPF
                var d = new DocumentoClinicoNaTela(id, r.Id, documento.Tipo, DocumentoClinico.Gerar(documento.Tipo, id, relogio.Agora), titulo, t, esp, cid, itens,
                    r.Paciente, r.Idade ?? IdadeDa(ficha, r.Data), ficha?.Dados.Cpf, r.Profissional, quem?.Conselho ?? "CRM 000000/RJ", Clinica, r.Data, relogio.Agora)
                {
                    // v107: quem assina, para a assinatura digitalizada; fora da lista de assinantes do paciente, pelo nome do cadastro.
                    ProfissionalId = quem?.ProfissionalId ?? recepcao.ProfissionalPeloNome(sp, r.Profissional),
                    // Como o núcleo (dono, 27/11/2026): o cabeçalho do paciente vai com o documento; a folha emitida bate com a prévia.
                    DadosDoPaciente = await profissionais.CabecalhoAsync(r.PacienteId, ct: ct),
                    Medidas = documento.Tipo == TipoDeDocumentoClinico.Laudo ? MedidasGuardadas.DoJson(MedidasGuardadas.ParaJson(MedidasGuardadas.QueEstaoNoTexto(documento.Medidas, t))) : null, // v111, como o motor
                };
                banco.Documentos[id] = new DocumentoGuardado(d, r.PacienteId);
                return new DocumentoEmitido(ResultadoDaAcao.Feito($"{RotulosDosDocumentos.Rotulo(d.Tipo)} pronto para imprimir", id), d);
            }
            catch (RegraVioladaException e)
            {
                return new DocumentoEmitido(Recusa(e), null);
            }
        }

        /// <summary>Sem atendimento, a idade vem do nascimento da ficha (como o núcleo, PacienteAsync), na data do documento.</summary>
        private static int? IdadeDa(FichaDoPaciente? ficha, DateOnly data) =>
            ficha?.Dados.DataDeNascimento is { } n && n <= data ? CDML.Dominio.Recepcao.Paciente.Idade(n, data) : null;

        public async Task<DocumentoClinicoNaTela?> DocumentoAsync(Guid documentoId, CancellationToken ct = default) =>
            await LeAsync(ct) && banco.Documentos.TryGetValue(documentoId, out var d) ? d.Dados : null;

        public Task<ResultadoDaAcao> PreencherFichaAsync(Guid atendimentoId, Guid modeloId, IReadOnlyDictionary<string, string?> respostas, CancellationToken ct = default)
        {
            if (!Atende || !banco.Atendimentos.TryGetValue(atendimentoId, out var r)) return Task.FromResult(ResultadoDaAcao.Recusado("Atendimento não encontrado."));
            if (r.Situacao == SituacaoDoAtendimentoClinico.Finalizado) return Task.FromResult(ResultadoDaAcao.Recusado("O atendimento já foi finalizado: a ficha não muda mais."));
            if (!banco.ModelosDeFicha.TryGetValue(modeloId, out var m))
            {
                // O modelo do catálogo vira modelo gravado da especialidade na primeira ficha (como no motor).
                if (CDML.Aplicacao.Consultorio.Modelos.CatalogoDeModelosDeEvolucao.Padrao.PorId(modeloId) is not { } c) return Task.FromResult(ResultadoDaAcao.Recusado("Modelo não encontrado: recarregue a tela."));
                m = banco.ModelosDeFicha.Values.FirstOrDefault(x => x.Ativo && x.Nome == c.Nome && x.Especialidade == c.Especialidade)
                    ?? ModeloDeFicha.Criar(ProfissionalDaPrevia, UsoDoModeloDeFicha.Evolucao, c.Nome, c.Especialidade, c.Campos.Select(x => ((string?)x.Rotulo, x.Tipo, x.Unidade)), relogio.Agora);
                banco.ModelosDeFicha[m.Id] = m;
            }
            try
            {
                var lidas = new Dictionary<string, string?>(respostas, StringComparer.OrdinalIgnoreCase);
                var lista = m.Campos.Select(c => new RespostaNaTela(c.Rotulo, c.Tipo, c.Unidade, FichaPreenchida.Normalizar(c, lidas.GetValueOrDefault(c.Rotulo)))).ToList();
                var chave = (r.Id, m.Uso);
                var id = banco.Fichas.TryGetValue(chave, out var antes) ? antes.Dados.Id : Guid.NewGuid();
                banco.Fichas[chave] = new FichaGuardada(new FichaPreenchidaNaTela(id, m.Uso, m.Id, m.Nome, lista, relogio.Agora), r.Id);
                return Task.FromResult(ResultadoDaAcao.Feito("Ficha salva", id));
            }
            catch (RegraVioladaException e)
            {
                return Task.FromResult(Recusa(e));
            }
        }

        public async Task<ModelosDoProfissional> ModelosAsync(CancellationToken ct = default)
        {
            banco.SemearModelos(relogio.Agora);
            var minha = await agenda.MinhaAgendaAsync(relogio.Hoje, ct);
            return !Atende || !minha.Ligado
                ? new ModelosDoProfissional(false, null, null, [], LeOsDaClinica ? TextosDaClinica() : [], [], CuidaDaClinica)
                : new ModelosDoProfissional(true, minha.Profissional, EspecialidadeDaPrevia, Modelos(), TextosAtivos(), CidsDela(), CuidaDaClinica);
        }

        public Task<ResultadoDaAcao> SalvarModeloDeFichaAsync(Guid? modeloId, ModeloDeFichaInformado modelo, CancellationToken ct = default) => Fazer(() =>
        {
            var campos = (modelo.Campos ?? []).Select(c => ((string?)c.Rotulo, c.Tipo, c.Unidade)).ToList();
            if (modeloId is { } id && banco.ModelosDeFicha.TryGetValue(id, out var m))
            {
                if (m.ProfissionalId != ProfissionalDaPrevia) return ResultadoDaAcao.Recusado("Este modelo é de outro profissional: só quem criou altera.");
                m.Alterar(modelo.Nome, modelo.Especialidade, campos, relogio.Agora);
                return ResultadoDaAcao.Feito("Modelo salvo", m.Id);
            }

            var novo = ModeloDeFicha.Criar(ProfissionalDaPrevia, modelo.Uso, modelo.Nome, modelo.Especialidade, campos, relogio.Agora);
            banco.ModelosDeFicha[novo.Id] = novo;
            return ResultadoDaAcao.Feito("Modelo salvo", novo.Id);
        });

        public Task<ResultadoDaAcao> ArquivarModeloDeFichaAsync(Guid modeloId, CancellationToken ct = default) => Fazer(() =>
        {
            if (!banco.ModelosDeFicha.TryGetValue(modeloId, out var m) || m.ProfissionalId != ProfissionalDaPrevia) return ResultadoDaAcao.Recusado("Só quem criou arquiva o modelo.");
            m.Arquivar(relogio.Agora);
            return ResultadoDaAcao.Feito("Modelo arquivado");
        });

        public Task<ResultadoDaAcao> SalvarTextoAsync(Guid? modeloId, ModeloDeTextoInformado modelo, CancellationToken ct = default) => modelo.DaClinica ? SalvarDaClinica(modeloId, modelo) : Fazer(() =>
        {
            // A regra do motor (ModelosDaEvolucao): um nome, um modelo da evolução por médico.
            if (modelo.Tipo == TipoDeModeloDeTexto.ModeloDaEvolucao && banco.Textos.Values.Any(t => t.Ativo && t.Tipo == TipoDeModeloDeTexto.ModeloDaEvolucao
                && t.ProfissionalId == ProfissionalDaPrevia && t.Id != (modeloId ?? Guid.Empty) && CDML.Aplicacao.Consultorio.Modelos.ModelosDaEvolucao.MesmoNome(t.Nome, modelo.Nome)))
            {
                throw new RegraVioladaException(CDML.Aplicacao.Consultorio.Modelos.ModelosDaEvolucao.FraseNomeRepetido, "nome");
            }

            if (modeloId is { } id && banco.Textos.TryGetValue(id, out var m))
            {
                m.Alterar(modelo.Nome, MarcadoresDoDocumento.SemChaves(modelo.Texto), relogio.Agora); // modelo é texto puro (dono, 27/11)
                m.Compartilhar(modelo.Compartilhado, relogio.Agora);
                return ResultadoDaAcao.Feito("Modelo salvo", m.Id);
            }

            var novo = ModeloDeTexto.Criar(ProfissionalDaPrevia, modelo.Tipo, modelo.Nome, MarcadoresDoDocumento.SemChaves(modelo.Texto), relogio.Agora);
            novo.Compartilhar(modelo.Compartilhado, relogio.Agora);
            banco.Textos[novo.Id] = novo;
            return ResultadoDaAcao.Feito(novo.Tipo == TipoDeModeloDeTexto.FraseDaEvolucao ? "Frase salva" : "Modelo salvo", novo.Id);
        });

        public Task<ResultadoDaAcao> ArquivarTextoAsync(Guid modeloId, CancellationToken ct = default) => banco.DaClinica.ContainsKey(modeloId) ? ArquivarDaClinica(modeloId) : Fazer(() =>
        {
            if (!banco.Textos.TryGetValue(modeloId, out var m)) return ResultadoDaAcao.Recusado("Não encontrado: recarregue a tela.");
            m.Arquivar(relogio.Agora);
            return ResultadoDaAcao.Feito("Arquivado");
        });

        public Task<ResultadoDaAcao> FavoritarCidAsync(string? cid, string? descricao, CancellationToken ct = default) => Fazer(() =>
        {
            var f = CidFavorito.Criar(ProfissionalDaPrevia, cid, descricao, relogio.Agora);
            if (banco.Cids.Values.FirstOrDefault(c => c.Cid == f.Cid) is { } existente) return ResultadoDaAcao.Feito("CID nos favoritos", existente.Id);
            banco.Cids[f.Id] = f;
            return ResultadoDaAcao.Feito("CID nos favoritos", f.Id);
        });

        public Task<ResultadoDaAcao> DesfavoritarCidAsync(Guid favoritoId, CancellationToken ct = default) =>
            Fazer(() => banco.Cids.TryRemove(favoritoId, out _) ? ResultadoDaAcao.Feito("CID fora dos favoritos") : ResultadoDaAcao.Recusado("Não encontrado: recarregue a tela."));

        private Task<ResultadoDaAcao> Fazer(Func<ResultadoDaAcao> acao)
        {
            if (!Atende) return Task.FromResult(ResultadoDaAcao.Recusado("Só o profissional de saúde ligado a este usuário mexe nos modelos."));
            try
            {
                return Task.FromResult(acao());
            }
            catch (RegraVioladaException e)
            {
                return Task.FromResult(Recusa(e));
            }
        }

        private static ResultadoDaAcao Recusa(RegraVioladaException e) => e.Campo is { Length: > 0 } c
            ? ResultadoDaAcao.Recusado("Nada foi gravado. Corrija o campo marcado.", new Dictionary<string, string> { [char.ToUpperInvariant(c[0]) + c[1..]] = e.Message })
            : ResultadoDaAcao.Recusado(e.Message);
    }

    private static ModeloDeTexto Compartilhado(ModeloDeTexto m, DateTimeOffset agora)
    {
        m.Compartilhar(true, agora);
        return m;
    }
}
