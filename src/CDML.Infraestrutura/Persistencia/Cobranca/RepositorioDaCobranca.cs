using CDML.Aplicacao.Cobranca.Portas;
using CDML.Dominio.Cobranca;
using Microsoft.EntityFrameworkCore;

namespace CDML.Infraestrutura.Persistencia.Cobranca;

/// <summary>As tabelas da régua no BancoCdml. Um <see cref="SalvarAsync"/> grava tudo o que foi acrescentado, numa transação.</summary>
public sealed class RepositorioDaCobranca(BancoCdml banco) : IRepositorioDaCobranca
{
    private const string Itens = "_itens";
    private const string Tentativas = "_tentativas";

    private IQueryable<EnvioDeCobranca> Envios => banco.Set<EnvioDeCobranca>().Include(Itens).Include(Tentativas).AsSplitQuery();

    public Task<Regua?> ObterReguaAsync(CancellationToken ct = default) =>
        banco.Set<Regua>().Include("_etapas").OrderBy(r => r.Id).FirstOrDefaultAsync(ct);

    public void Adicionar(Regua regua) => banco.Add(regua);

    public void Adicionar(EnvioDeCobranca envio) => banco.Add(envio);

    public void Adicionar(PausaDaCobranca pausa) => banco.Add(pausa);

    public void Adicionar(RecusaDeContato recusa) => banco.Add(recusa);

    public void Adicionar(RegistroDaTrilhaDeCobranca registro) => banco.Add(registro);

    public async Task<IReadOnlyList<PausaDaCobranca>> PausasEmVigorAsync(DateOnly dia, CancellationToken ct = default) =>
        await banco.Set<PausaDaCobranca>()
            .Where(p => p.EncerradaEm == null
                && (p.Ate >= dia || (p.Motivo == MotivoDaPausa.PromessaDePagamento && !p.AvisoDeVencimentoGerado)))
            .ToListAsync(ct);

    public async Task<IReadOnlyList<PausaDaCobranca>> PausasDoDevedorAsync(Guid devedorId, CancellationToken ct = default) =>
        await banco.Set<PausaDaCobranca>().Where(p => p.DevedorId == devedorId).ToListAsync(ct);

    public Task<PausaDaCobranca?> ObterPausaAsync(Guid id, CancellationToken ct = default) =>
        banco.Set<PausaDaCobranca>().FirstOrDefaultAsync(p => p.Id == id, ct);

    public async Task<IReadOnlySet<Guid>> DevedoresComRecusaAsync(CancellationToken ct = default) =>
        (await banco.Set<RecusaDeContato>().Where(r => r.RetiradaEm == null).Select(r => r.DevedorId).ToListAsync(ct)).ToHashSet();

    public Task<RecusaDeContato?> RecusaAtivaAsync(Guid devedorId, CancellationToken ct = default) =>
        banco.Set<RecusaDeContato>().FirstOrDefaultAsync(r => r.DevedorId == devedorId && r.RetiradaEm == null, ct);

    public async Task<IReadOnlySet<MarcaDeEtapa>> MarcasDasParcelasAsync(IReadOnlyCollection<Guid> parcelas, CancellationToken ct = default)
    {
        if (parcelas.Count == 0)
        {
            return new HashSet<MarcaDeEtapa>();
        }

        var ids = parcelas.Distinct().ToList();
        var marcas = await banco.Set<ItemDoEnvio>()
            .Where(i => i.EtapaId != null && ids.Contains(i.ParcelaId))
            .Select(i => new { i.ParcelaId, i.EtapaId })
            .ToListAsync(ct);
        return marcas.Select(m => new MarcaDeEtapa(m.ParcelaId, m.EtapaId!.Value)).ToHashSet();
    }

    public async Task<IReadOnlyList<MensagemAoPaciente>> MensagensAoPacienteAsync(DateOnly de, DateOnly ate, CancellationToken ct = default) =>
        (await banco.Set<EnvioDeCobranca>()
            .Where(e => e.DiaDeReferencia >= de && e.DiaDeReferencia <= ate
                && e.Canal != CanalDeCobranca.AvisoInterno && e.Situacao != SituacaoDoEnvio.Cancelado)
            .Select(e => new { e.DevedorId, e.DiaDeReferencia })
            .ToListAsync(ct))
        .Select(e => new MensagemAoPaciente(e.DevedorId, e.DiaDeReferencia))
        .ToList();

    public async Task<bool> EtapaJaFoiUsadaAsync(Guid etapaId, CancellationToken ct = default) =>
        await banco.Set<EnvioDeCobranca>().AnyAsync(e => e.EtapaId == etapaId, ct)
        || await banco.Set<ItemDoEnvio>().AnyAsync(i => i.EtapaId == etapaId, ct);

    public Task<EnvioDeCobranca?> ObterEnvioAsync(Guid id, CancellationToken ct = default) =>
        Envios.FirstOrDefaultAsync(e => e.Id == id, ct);

    public async Task<IReadOnlyList<EnvioDeCobranca>> EnviosNaSituacaoAsync(SituacaoDoEnvio situacao, CanalDeCobranca? canal, int maximo, CancellationToken ct = default) =>
        await Envios
            .Where(e => e.Situacao == situacao && (canal == null || e.Canal == canal))
            .OrderBy(e => e.CriadoEm)
            .Take(maximo)
            .ToListAsync(ct);

    public async Task<IReadOnlyList<EnvioDeCobranca>> EnviosEmAbertoAsync(int maximo, CancellationToken ct = default) =>
        await Envios
            .Where(e => e.Situacao == SituacaoDoEnvio.Pendente || e.Situacao == SituacaoDoEnvio.AguardandoEquipe
                || e.Situacao == SituacaoDoEnvio.AvisoAberto || e.Situacao == SituacaoDoEnvio.NaoConfigurado || e.Situacao == SituacaoDoEnvio.GravadoEmArquivo
                || e.Situacao == SituacaoDoEnvio.Recusado)
            .OrderBy(e => e.CriadoEm)
            .Take(maximo)
            .ToListAsync(ct);

    public async Task<IReadOnlyList<EnvioDeCobranca>> EnviosEmAbertoDasParcelasAsync(IReadOnlyCollection<Guid> parcelas, CancellationToken ct = default)
    {
        var ids = parcelas.Distinct().ToList();
        var envioIds = await banco.Set<ItemDoEnvio>().Where(i => ids.Contains(i.ParcelaId)).Select(i => i.EnvioId).Distinct().ToListAsync(ct);
        return await Envios
            .Where(e => envioIds.Contains(e.Id)
                && (e.Situacao == SituacaoDoEnvio.Pendente || e.Situacao == SituacaoDoEnvio.AguardandoEquipe
                    || e.Situacao == SituacaoDoEnvio.AvisoAberto || e.Situacao == SituacaoDoEnvio.NaoConfigurado || e.Situacao == SituacaoDoEnvio.GravadoEmArquivo
                    || e.Situacao == SituacaoDoEnvio.Recusado))
            .ToListAsync(ct);
    }

    public async Task<IReadOnlyList<EnvioDeCobranca>> EnviosDoDevedorAsync(Guid devedorId, CancellationToken ct = default) =>
        await Envios.Where(e => e.DevedorId == devedorId).OrderBy(e => e.CriadoEm).ToListAsync(ct);

    public async Task<IReadOnlyList<EnvioDeCobranca>> EnviosDoPeriodoAsync(DateOnly de, DateOnly ate, CancellationToken ct = default) =>
        await Envios.Where(e => e.DiaDeReferencia >= de && e.DiaDeReferencia <= ate).OrderBy(e => e.CriadoEm).ToListAsync(ct);

    public async Task<IReadOnlyList<RegistroDaTrilhaDeCobranca>> TrilhaAsync(Guid? alvoId, int maximo, CancellationToken ct = default) =>
        await banco.Set<RegistroDaTrilhaDeCobranca>()
            .Where(t => alvoId == null || t.AlvoId == alvoId)
            .OrderByDescending(t => t.Em)
            .Take(maximo)
            .ToListAsync(ct);

    public Task SalvarAsync(CancellationToken ct = default) => banco.SaveChangesAsync(ct);
}
