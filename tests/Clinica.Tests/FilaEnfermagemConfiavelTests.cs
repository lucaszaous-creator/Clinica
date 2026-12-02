using Clinica.Application.Servicos;
using Clinica.Application.Tablet;
using Clinica.Domain;
using Clinica.Domain.Entities;
using Clinica.Infrastructure;
using Microsoft.EntityFrameworkCore;
using Xunit;

namespace Clinica.Tests;

/// <summary>
/// A FILA DA ENFERMAGEM CONFIÁVEL (dez/2026, decisão do dono): a enfermeira evolui dias depois, então nada sai da fila
/// por tempo — sai só por ação da recepção (Cancelado, Faltou, Remarcar, remarcação criando horário novo). O horário
/// vencido sem chegada FICA, com a etiqueta, e aparece na conciliação da recepção. Dados fictícios.
/// </summary>
public sealed partial class AtendimentoTabletTests
{
    /// <summary>O relógio destes testes está em set/2026, antes do corte das pendências: a fila de teste não corta.</summary>
    private static readonly DateOnly SemCorte = DateOnly.MinValue;

    [Fact]
    public async Task Pendencias_comecam_no_corte_e_o_anterior_fica_em_Todas()
    {
        await PrepararBSV(); await Enfermeira();
        var corte = SessoesEnfermagemNaTela.PendenciasDesde;
        Assert.Equal(new DateOnly(2026, 10, 10), corte);
        var hoje = new DateOnly(2026, 12, 1);
        var antes = await Bsv(corte.AddDays(-1).ToDateTime(new(17, 0)), StatusAgendamento.Realizado);
        var noCorte = await Bsv(corte.ToDateTime(new(7, 0)), StatusAgendamento.Realizado);
        horario.DataHora = hoje.AddDays(1).ToDateTime(new(9, 0)); await db.SaveChangesAsync();
        var fila = new SessoesEnfermagemService(db); // o corte de verdade

        foreach (var situacao in new[] { "Pendentes", "DiaEPendentes" })
        {
            var ids = (await fila.ListarAsync(usuario.Id, new(Situacao: situacao), hoje)).Itens.Select(i => i.Id).ToList();
            Assert.Contains(noCorte.Id, ids);
            Assert.DoesNotContain(antes.Id, ids);
        }
        // Nada some do sistema: o anterior ao corte continua em "Todas", sem evolução criada.
        var todas = (await fila.ListarAsync(usuario.Id, new(Situacao: "Todas", Fim: hoje), hoje)).Itens;
        Assert.False(Assert.Single(todas, i => i.Id == antes.Id).Registrada);
        Assert.Empty(db.EvolucoesEnfermagem.Where(e => e.AgendamentoId == antes.Id));
    }

    private async Task<Agendamento> Bsv(DateTime quando, StatusAgendamento status = StatusAgendamento.Agendado,
        DateTime? criadoEm = null, DateTime? chegada = null, int? pacienteId = null)
    {
        var a = new Agendamento
        {
            PacienteId = pacienteId ?? horario.PacienteId, ProfissionalId = horario.ProfissionalId, DataHora = quando,
            ModalidadePrevista = ModalidadeAtendimento.BsvApenas, Status = status, CriadoEm = criadoEm, ChegadaEm = chegada
        };
        db.Agendamentos.Add(a); await db.SaveChangesAsync(); return a;
    }

    private Task<SessoesEnfermagemPagina> Fila(string situacao, DateOnly? hoje = null)
        => new SessoesEnfermagemService(db, SemCorte).ListarAsync(usuario.Id, new(Situacao: situacao), hoje ?? svc.Hoje);

    private async Task<IReadOnlyList<int>> Pendentes(DateOnly? hoje = null)
        => (await Fila("Pendentes", hoje)).Itens.Select(i => i.Id).ToList();

    [Fact]
    public async Task Vencido_sem_chegada_fica_na_fila_com_a_etiqueta_sem_prazo_e_vai_para_a_conciliacao_da_recepcao()
    {
        await PrepararBSV(); await Enfermeira();
        var antigo = await Bsv(svc.Hoje.AddDays(-60).ToDateTime(new(9, 0)), criadoEm: svc.Hoje.AddDays(-70).ToDateTime(new(9, 0)));
        var comChegada = await Bsv(svc.Hoje.AddDays(-3).ToDateTime(new(9, 0)), chegada: svc.Hoje.AddDays(-3).ToDateTime(new(8, 50)));

        var fila = await Fila("Pendentes");
        var semChegada = Assert.Single(fila.Itens, i => i.Id == antigo.Id);
        Assert.True(semChegada.PresencaNaoConfirmada);
        Assert.Equal("Presença não confirmada pela recepção", semChegada.Etiqueta);
        var chegou = Assert.Single(fila.Itens, i => i.Id == comChegada.Id);
        Assert.Null(chegou.Etiqueta);
        Assert.Contains((await Fila("DiaEPendentes")).Itens, i => i.Id == antigo.Id);

        // Hoje, ainda sem chegada, não é etiqueta: o paciente pode estar a caminho.
        horario.DataHora = svc.Hoje.ToDateTime(new(8, 0)); await db.SaveChangesAsync();
        Assert.Null(Assert.Single((await Fila("Hoje")).Itens, i => i.Id == horario.Id).Etiqueta);

        // A recepção vê o mesmo horário na conciliação da agenda (Faltou, lançar, substituir).
        var conciliacao = await new ConciliacaoAgendaService(repo).LevantarAsync(svc.Hoje);
        Assert.Contains(conciliacao.Parados, p => p.AgendamentoId == antigo.Id);

        // A recepção confirma a presença: a etiqueta some sozinha, e a linha continua pendente de evolução.
        antigo.ChegadaEm = antigo.DataHora; await db.SaveChangesAsync();
        Assert.Null(Assert.Single((await Fila("Pendentes")).Itens, i => i.Id == antigo.Id).Etiqueta);
    }

    [Fact]
    public async Task Cancelado_ou_Faltou_marcado_depois_tira_da_fila_sozinho()
    {
        await PrepararBSV(); await Enfermeira();
        var faltou = await Bsv(svc.Hoje.AddDays(-5).ToDateTime(new(9, 0)));
        var cancelado = await Bsv(svc.Hoje.AddDays(-4).ToDateTime(new(9, 0)), StatusAgendamento.Realizado);
        Assert.Contains(faltou.Id, await Pendentes());
        Assert.Contains(cancelado.Id, await Pendentes());

        faltou.Status = StatusAgendamento.Faltou;
        cancelado.Status = StatusAgendamento.Cancelado;
        await db.SaveChangesAsync();
        foreach (var situacao in new[] { "Pendentes", "DiaEPendentes", "Todas" })
            Assert.DoesNotContain((await Fila(situacao)).Itens, i => i.Id == faltou.Id || i.Id == cancelado.Id);
    }

    [Fact]
    public async Task Remarcar_tira_da_data_antiga_e_so_volta_no_dia_novo()
    {
        await PrepararBSV(); await Enfermeira();
        horario.DataHora = svc.Hoje.AddDays(-2).ToDateTime(new(9, 0)); await db.SaveChangesAsync();
        Assert.Contains(horario.Id, await Pendentes());

        var novoDia = svc.Hoje.AddDays(3);
        await new AgendaService(repo, new AtendimentoService(repo)).RemarcarAsync(horario.Id, novoDia.ToDateTime(new(10, 0)), null);
        db.ChangeTracker.Clear();

        Assert.DoesNotContain(horario.Id, await Pendentes());
        Assert.DoesNotContain((await Fila("DiaEPendentes")).Itens, i => i.Id == horario.Id);
        Assert.DoesNotContain((await Fila("Hoje")).Itens, i => i.Id == horario.Id);
        var noDiaNovo = Assert.Single((await Fila("Hoje", novoDia)).Itens, i => i.Id == horario.Id);
        Assert.Null(noDiaNovo.Etiqueta);
    }

    [Fact]
    public async Task Remarcacao_criando_horario_novo_tira_o_antigo_mesmo_dias_depois()
    {
        await PrepararBSV(); await Enfermeira();
        var dia = svc.Hoje.AddDays(-6).ToDateTime(new(9, 0));
        var antigo = await Bsv(dia, criadoEm: dia.AddDays(-14));
        Assert.Contains(antigo.Id, await Pendentes());

        // Dias depois, a recepção marca um BSV novo em vez de usar Remarcar: o antigo sai sozinho, em todas as vistas.
        var novo = await Bsv(dia.AddDays(4), criadoEm: dia.AddDays(3));
        Assert.DoesNotContain(antigo.Id, await Pendentes());
        foreach (var situacao in new[] { "DiaEPendentes", "Todas" })
            Assert.DoesNotContain((await Fila(situacao)).Itens, i => i.Id == antigo.Id);
        Assert.Contains(novo.Id, await Pendentes());

        // O novo cancelado não remarca nada: o antigo volta.
        novo.Status = StatusAgendamento.Cancelado; await db.SaveChangesAsync();
        Assert.Contains(antigo.Id, await Pendentes());
    }

    private async Task<int> NovoPaciente(string nome)
    {
        var p = new Paciente { Nome = nome, Convenio = Convenio.UnimedPadrao };
        db.Pacientes.Add(p); await db.SaveChangesAsync(); return p.Id;
    }

    [Fact]
    public async Task Horario_novo_que_nao_e_remarcacao_nao_tira_o_antigo()
    {
        await PrepararBSV(); await Enfermeira();
        var dia = svc.Hoje.AddDays(-10).ToDateTime(new(9, 0));
        // Cada caso com o seu paciente fictício: a regra olha os horários do MESMO paciente.
        // A SÉRIE: o próximo BSV marcado ANTES da hora deste — o paciente pode ter vindo sem a chegada registrada.
        var p1 = await NovoPaciente("Paciente série");
        var serie = await Bsv(dia, criadoEm: dia.AddDays(-20), pacienteId: p1);
        await Bsv(dia.AddDays(3), criadoEm: dia.AddDays(-20).AddMinutes(1), pacienteId: p1);
        // Criado depois dos 7 dias: não é a remarcação deste.
        var p2 = await NovoPaciente("Paciente tardio");
        var tardio = await Bsv(dia, criadoEm: dia.AddDays(-20), pacienteId: p2);
        await Bsv(dia.AddDays(9), criadoEm: dia.AddDays(8), pacienteId: p2);
        // Com chegada registrada: veio.
        var p3 = await NovoPaciente("Paciente com chegada");
        var chegou = await Bsv(dia, criadoEm: dia.AddDays(-20), chegada: dia, pacienteId: p3);
        await Bsv(dia.AddDays(4), criadoEm: dia.AddDays(2), pacienteId: p3);
        // O horário novo é de OUTRO paciente.
        var p4 = await NovoPaciente("Paciente sem relação");
        var alheio = await Bsv(dia, criadoEm: dia.AddDays(-20), pacienteId: p4);
        await Bsv(dia.AddDays(4), criadoEm: dia.AddDays(3), pacienteId: outro.PacienteId);
        // Com registro da enfermagem: a sessão aconteceu.
        var p5 = await NovoPaciente("Paciente evoluído");
        var evoluido = await Bsv(dia, criadoEm: dia.AddDays(-20), pacienteId: p5);
        db.EvolucoesEnfermagem.Add(new EvolucaoEnfermagem { PacienteId = p5, AgendamentoId = evoluido.Id, Data = DateOnly.FromDateTime(dia),
            Hora = new(9, 0), Texto = "Chegada fictícia", FaseAtendimento = "Chegada", AutorNome = "Enfermagem teste", AutorConselho = "COREN teste" });
        await db.SaveChangesAsync();
        await Bsv(dia.AddDays(2), criadoEm: dia.AddDays(1), pacienteId: p5);
        // O horário novo é de OUTRA modalidade (consulta): não é a remarcação do BSV.
        var p6 = await NovoPaciente("Paciente consulta");
        var bsv = await Bsv(dia, criadoEm: dia.AddDays(-20), pacienteId: p6);
        var consulta = await Bsv(dia.AddDays(2), criadoEm: dia.AddDays(1), pacienteId: p6);
        consulta.ModalidadePrevista = ModalidadeAtendimento.Consulta; await db.SaveChangesAsync();

        var pendentes = await Pendentes();
        Assert.Contains(serie.Id, pendentes);
        Assert.Contains(tardio.Id, pendentes);
        Assert.Contains(chegou.Id, pendentes);
        Assert.Contains(alheio.Id, pendentes);
        Assert.Contains(evoluido.Id, pendentes);
        Assert.Contains(bsv.Id, pendentes);
    }

    [Fact]
    public async Task Aviso_de_outro_BSV_no_mesmo_dia_e_de_evolucao_a_ate_4_dias()
    {
        await PrepararBSV(); await Enfermeira();
        var dia = svc.Hoje.AddDays(-8);
        horario.DataHora = dia.ToDateTime(new(9, 0)); horario.Status = StatusAgendamento.Realizado;
        horario.ChegadaEm = horario.DataHora; await db.SaveChangesAsync();
        await Bsv(dia.ToDateTime(new(14, 50)), StatusAgendamento.Cancelado);
        var remarcado = await Bsv(dia.AddDays(3).ToDateTime(new(9, 0)), StatusAgendamento.Realizado, chegada: dia.AddDays(3).ToDateTime(new(9, 0)));
        var e = await Enfermagem(remarcado.Id); e.Data = dia.AddDays(3); e.FaseAtendimento = "Chegada";
        var longe = await Enfermagem(null); longe.Data = dia.AddDays(-6);
        await db.SaveChangesAsync();

        var linha = Assert.Single((await Fila("Pendentes")).Itens, i => i.Id == horario.Id);
        Assert.Equal(["Outro BSV no mesmo dia: 14:50 (cancelado)", $"Possível remarcação: evoluído em {dia.AddDays(3):dd/MM}"], linha.Avisos);
        // Só AVISA: a linha continua pendente. A outra sessão, sem nada a 4 dias, não leva aviso.
        Assert.False(linha.Registrada);
        Assert.Null((await Fila("Todas")).Itens.Single(i => i.Id == remarcado.Id).Avisos);
    }

    [Fact]
    public void Avisos_sao_regra_pura_da_Application()
    {
        var dia = new DateTime(2026, 11, 19, 9, 0, 0);
        var item = new SessaoEnfermagemItem(10, 1, "Paciente fictícia", dia, "Médico fictício", ModalidadeAtendimento.BsvApenas,
            77, false, false, false, true);
        var horarios = new[]
        {
            new AvisosDaSessaoEnfermagem.OutroHorario(10, 1, dia, StatusAgendamento.Realizado),
            new AvisosDaSessaoEnfermagem.OutroHorario(11, 1, dia.AddHours(1), StatusAgendamento.Realizado),
            new AvisosDaSessaoEnfermagem.OutroHorario(12, 2, dia, StatusAgendamento.Cancelado),
            new AvisosDaSessaoEnfermagem.OutroHorario(13, 1, dia.AddDays(1), StatusAgendamento.Agendado),
        };
        var evolucoes = new[]
        {
            new AvisosDaSessaoEnfermagem.EvolucaoDoPaciente(1, 10, DateOnly.FromDateTime(dia)),
            new AvisosDaSessaoEnfermagem.EvolucaoDoPaciente(1, 20, new(2026, 11, 15)),
            new AvisosDaSessaoEnfermagem.EvolucaoDoPaciente(1, 21, new(2026, 11, 22)),
            new AvisosDaSessaoEnfermagem.EvolucaoDoPaciente(1, 22, new(2026, 11, 24)),
            new AvisosDaSessaoEnfermagem.EvolucaoDoPaciente(2, 23, new(2026, 11, 20)),
        };
        Assert.Equal(["Outro BSV no mesmo dia: 10:00 (realizado)", "Possível remarcação: evoluído em 15/11 e 22/11"],
            AvisosDaSessaoEnfermagem.Calcular(item, horarios, evolucoes));
        Assert.Empty(AvisosDaSessaoEnfermagem.Calcular(item with { ChegadaRegistrada = true, AposAplicacaoRegistrada = true }, horarios, evolucoes));
    }
}
