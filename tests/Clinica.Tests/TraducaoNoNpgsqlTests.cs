using Clinica.Application.Modelos;
using Clinica.Domain;
using Clinica.Domain.Entities;
using Clinica.Infrastructure;
using FluentAssertions;
using Microsoft.EntityFrameworkCore;
using Xunit;

namespace Clinica.Tests;

/// <summary>
/// As consultas novas TRADUZEM para o SQL do provedor que a clínica usa (parcela 74, 2ª rodada).
///
/// Por que esta suíte existe
/// -------------------------
/// A auditoria da parcela 74 achou uma consulta que <b>estourava em runtime</b>:
/// <c>AnexosDoPacienteAsync</c> filtrava por <c>!a.Evolucao.Cancelada</c>, e <c>Cancelada</c>
/// é propriedade DERIVADA (<c>=&gt; CanceladaEm is not null</c>), não mapeada. O EF recusa
/// com <i>"Translation of member 'Cancelada' failed"</i>. Nada disso quebra o build: a
/// tradução acontece em RUNTIME, e o método não tinha um único teste que o executasse.
///
/// ⚠️ E há um agravante que a suíte inteira do projeto tem: <b>os testes rodam em SQLite e a
/// clínica roda Postgres</b>, e o suporte a tradução DIFERE entre provedores — um
/// <c>GroupBy</c> ou uma função de string que o SQLite aceita pode não existir no Npgsql.
/// Isso é a mesma família do <c>xmin</c> e das datas com fuso.
///
/// Como ela funciona, e por que é barata
/// -------------------------------------
/// <c>ToQueryString()</c> COMPILA a consulta contra o provedor real e devolve o SQL — <b>sem
/// abrir conexão nenhuma</b>. A cadeia aponta para um banco que não existe e isso não importa:
/// se a expressão não for traduzível, a compilação lança aqui, no <c>dotnet test</c>, meses
/// antes de a clínica esbarrar.
///
/// <b>Consulta nova que use navegação, agregação ou função entra aqui.</b>
/// </summary>
public class TraducaoNoNpgsqlTests
{
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void Conclusao_por_profissional_traduz_o_recorte_com_o_prazo_do_cadastro(bool comChegada)
    {
        using var db = Postgres();
        var repo = new ClinicaRepositorio(db);
        var sql = new ConclusaoAutomaticaService(db, repo, new(repo, new(repo)), new(repo))
            .ConsultaAbertosDosProfissionaisComPrazo(new DateTime(2026, 11, 10, 19, 0, 0), comChegada, 0).ToQueryString();
        sql.Should().Contain("ConcluirAutomaticamenteHoras").And.Contain("ChegadaEm").And.Contain("LIMIT");
    }

    [Fact]
    public void Fila_da_enfermagem_traduz_a_remarcacao_por_horario_novo()
    {
        using var db = Postgres();
        SessoesEnfermagemService.Remarcados(db, db.Agendamentos, true).ToQueryString()
            .Should().Contain("CriadoEm").And.Contain("ChegadaEm").And.Contain("EvolucoesEnfermagem");
        SessoesEnfermagemService.Remarcados(db, db.Agendamentos, false).ToQueryString()
            .Should().Contain("NOT");
    }

    [Fact]
    public void Reservas_sem_ficha_traduzem_a_situacao_e_a_navegacao()
    {
        using var db = Postgres();
        var repo = new ClinicaRepositorio(db);
        repo.ConsultaReservasQuePodemSobrepor(new DateTime(2026, 11, 27, 10, 0, 0), new DateTime(2026, 11, 27, 10, 30, 0)).ToQueryString()
            .Should().Contain("ReservasDeHorario").And.Contain("Situacao").And.Contain("'Reservada'");
        repo.ConsultaReservasDoTelefone("5522999990001").ToQueryString()
            .Should().Contain("Telefone").And.Contain("Profissionais");
    }

    [Fact]
    public void Validade_do_A1_do_emitente_traduz_so_a_data()
    {
        using var db = Postgres();
        var sql = new ClinicaRepositorio(db).ConsultaValidadeDoA1(7).ToQueryString();
        sql.Should().Contain("ValidoAte").And.Contain("ProfissionalId").And.NotContain("ArquivoProtegido");
    }

    [Fact]
    public void Relatorio_de_atendimentos_traduz_todos_os_filtros_no_banco()
    {
        using var db = Postgres();
        var sql = new ClinicaRepositorio(db).ConsultaRelatorioDeAtendimentos(new FiltroRelatorioAtendimentos(
            new DateOnly(2026, 11, 1), new DateOnly(2026, 11, 30), Modalidade: "BsvApenas", Especialidade: "Psiquiatria",
            Convenio: "Amil", ProfissionalId: 3, Paciente: "ana")).ToQueryString();
        sql.Should().Contain("ModalidadeCodigo").And.Contain("EspecialidadeConsultaCodigo").And.Contain("ConvenioCodigo")
            .And.Contain("ProfissionalId").And.Contain("lower(").And.Contain("Codigos");
        new ClinicaRepositorio(db).ConsultaRelatorioDeAtendimentos(new FiltroRelatorioAtendimentos(
            new DateOnly(2026, 11, 1), new DateOnly(2026, 11, 30), Modalidade: "MODALIDADE-PERSONALIZADA", Convenio: "CVsulamerica"))
            .ToQueryString().Should().Contain("ModalidadeCodigo");
    }

    [Theory]
    [InlineData(FiltroListaPacientes.Todos)]
    [InlineData(FiltroListaPacientes.EmTratamento)]
    [InlineData(FiltroListaPacientes.CadastroIncompleto)]
    [InlineData(FiltroListaPacientes.ComHorarioHoje)]
    [InlineData(FiltroListaPacientes.SemConvenioDefinido)]
    [InlineData(FiltroListaPacientes.AniversarioNaSemana)]
    public void Busca_paginada_traduz_filtros_antes_do_limite(FiltroListaPacientes filtro)
    {
        using var db = Postgres();
        var sql = new ClinicaRepositorio(db).ConsultaPaginaPacientes("123", 100, 101, filtro).ToQueryString();
        sql.Should().Contain("LIMIT").And.Contain("OFFSET").And.Contain("ORDER BY").And.Contain("WHERE");
        if (filtro == FiltroListaPacientes.EmTratamento) sql.Should().Contain("EXISTS");
    }
    [Fact]
    public void Fichas_por_telefone_traduzem_a_limpeza_do_numero_no_banco_sem_a_foto()
    {
        using var db = Postgres();
        var sql = new ClinicaRepositorio(db).ConsultaFichasComTelefone(["22998765432", "5522998765432"], 6).ToQueryString();
        sql.Should().Contain("replace").And.Contain("LIMIT").And.NotContain("FotoMiniatura").And.NotContain("Observacoes");
    }

    [Fact]
    public void Documentos_para_assinar_traduzem_com_a_lista_de_tipos()
    {
        // A MESMA leitura do /posto/pendencias e da aba "Para assinar" (nov/2026): Contains sobre o array de tipos.
        using var db = Postgres();
        var sql = db.DocumentosClinicos.Where(Clinica.Domain.Regras.DocumentosParaAssinar.Do(7)).ToQueryString();
        sql.Should().Contain("AssinadoEm").And.Contain("PacienteAssinadoEm").And.Contain("CanceladoEm").And.Contain("ProfissionalId");
    }

    [Fact]
    public void Miniaturas_traduzem_em_projecao_sem_a_ficha()
    {
        using var db = Postgres();
        var sql = new ClinicaRepositorio(db).ConsultaMiniaturas([1, 2]).ToQueryString();
        sql.Should().Contain("FotoMiniatura").And.Contain("IS NOT NULL").And.NotContain("\"Nome\"").And.NotContain("Observacoes");
    }

    [Fact]
    public void Guias_do_paciente_desde_uma_data_traduzem_sem_rastreio()
    {
        using var db = Postgres();
        var sql = new ClinicaRepositorio(db).ConsultaCodigosDoPacienteDesde(7, new DateOnly(2026, 11, 1)).ToQueryString();
        sql.Should().Contain("PacienteId").And.Contain("DataPrevistaFaturamento");
    }

    [Fact]
    public void Autorizacoes_utilizaveis_do_convenio_traduzem()
    {
        using var db = Postgres();
        new ClinicaRepositorio(db).ConsultaAutorizacoesUtilizaveis("Particular", new DateOnly(2026, 11, 8))
            .ToQueryString().Should().Contain("DataValidade").And.Contain("Encerrada");
    }

    [Fact]
    public void Donos_dos_horarios_traduzem_em_projecao()
    {
        using var db = Postgres();
        new ClinicaRepositorio(db).ConsultaPacientesDosAgendamentos([1, 2]).ToQueryString().Should().Contain("PacienteId").And.NotContain("JOIN");
    }

    [Fact]
    public void Marcacoes_da_conferencia_traduzem_sem_trazer_a_ficha_inteira()
    {
        using var db = Postgres();
        var sql = new ClinicaRepositorio(db).ConsultaAgendamentosMarcados(new DateTime(2026, 10, 21), new DateTime(2026, 10, 22)).ToQueryString();
        sql.Should().Contain("CriadoEm").And.Contain("ORDER BY");
        // A ficha vem reduzida: sem a miniatura da foto nem as observações do paciente.
        sql.Should().NotContain("FotoMiniatura");
    }
    [Fact]
    public void Ocupacao_traduz_duracao_e_filtro_no_Postgres()
    {
        using var db = Postgres();
        new Clinica.Infrastructure.Planejamento.OcupacaoAgendaService(db)
            .ConsultaHorarios(new(2026, 10, 1), new(2026, 11, 1), 7).ToQueryString()
            .Should().Contain("interval").And.Contain("ProfissionalId").And.Contain("DuracaoPadraoMinutos");
    }
    [Fact]
    public void Planejamento_traduz_sobreposicao_com_duracao_do_profissional()
    {
        using var db = Postgres();
        new Clinica.Infrastructure.Planejamento.PlanejamentoEnfermagemService(db)
            .ConsultaHorarios(new DateTime(2026, 10, 16, 8, 0, 0), new DateTime(2026, 10, 16, 18, 0, 0))
            .ToQueryString().Should().Contain("interval").And.Contain("DuracaoPadraoMinutos");
    }

    [Fact]
    public void Codigos_em_aberto_traduz_ficha_leve_sem_foto()
    {
        using var db = Postgres();
        var repo = new ClinicaRepositorio(db);
        var geral = repo.ConsultaCodigosEmAberto(null).ToQueryString();
        geral.Should().Contain("\"Nome\"").And.NotContain("FotoMiniatura").And.NotContain("\"Observacoes\" AS");
        repo.ConsultaCodigosEmAberto(7).ToQueryString().Should().Contain("PacienteId");
    }

    [Fact]
    public void Agendamentos_para_leitura_traduz_sem_foto_do_paciente()
    {
        using var db = Postgres();
        new ClinicaRepositorio(db).ConsultaAgendamentosParaLeitura(new(2026, 10, 1), new(2026, 10, 2))
            .ToQueryString().Should().NotContain("FotoMiniatura").And.Contain("DuracaoPadraoMinutos");
    }

    [Fact]
    public void Pacientes_com_consultas_traduz_colecao_projetada_sem_foto()
    {
        using var db = Postgres();
        new ClinicaRepositorio(db).ConsultaPacientesComConsultas().ToQueryString()
            .Should().Contain("Consultas").And.NotContain("FotoMiniatura");
    }

    [Fact]
    public void Conferencias_em_lote_traduz_ids_no_Postgres()
    {
        using var db = Postgres();
        new ClinicaRepositorio(db).ConsultaConferenciasDosAtendimentos([1, 2]).ToQueryString().Should().Contain("AtendimentoId");
    }

    [Fact]
    public void Historico_de_obrigacao_traduz_grupo_e_ordem()
    {
        using var db = Postgres();
        new ClinicaRepositorio(db).ConsultaLancamentosDaObrigacao(Guid.NewGuid()).ToQueryString().Should()
            .Contain("GrupoObrigacao").And.Contain("ORDER BY");
    }

    [Fact]
    public void Conferencia_de_materiais_traduz_vinculo_com_atendimento()
    {
        using var db = Postgres();
        new ClinicaRepositorio(db).ConsultaConferenciaConsumo(42).ToQueryString().Should()
            .Contain("AtendimentoId").And.Contain("WHERE");
    }

    [Fact]
    public void Contas_do_parcelamento_traduzem_identificador_e_ordem()
    {
        using var db = Postgres();
        new ClinicaRepositorio(db).ConsultaContasDoParcelamento(Guid.NewGuid()).ToQueryString().Should()
            .Contain("GrupoParcelamento").And.Contain("ORDER BY").And.Contain("NumeroParcelaConta");
    }

    [Fact]
    public void Agenda_de_cartao_traduz_join_datas_e_exclusao_da_venda_integral()
    {
        using var db = Postgres();
        var repo = new ClinicaRepositorio(db);
        var dia = new DateOnly(2025, 1, 31);
        repo.ConsultaParcelasCartao().Where(p => (p.RecebidoEm ?? p.Previsao) >= dia
            && (p.RecebidoEm ?? p.Previsao) <= dia.AddMonths(1)).ToQueryString().Should()
            .Contain("JOIN").And.Contain("COALESCE").And.Contain("Status");
        repo.ConsultaParcelasCartao().Where(p => p.RecebidoEm == null && p.Previsao <= dia)
            .ToQueryString().Should().Contain("IS NULL").And.Contain("Previsao");
        repo.ConsultaParcelasCartao().Where(p => p.RecebidoEm >= dia && p.RecebidoEm <= dia)
            .ToQueryString().Should().Contain("RecebidoEm");
        repo.ConsultaLancamentosParaConciliacao(dia, dia).ToQueryString().Should().Contain("NOT EXISTS");
    }

    [Fact]
    public void Gestao_traduz_data_do_deposito_e_filtro_de_cobrancas_do_paciente()
    {
        using var db = Postgres();
        var repo = new ClinicaRepositorio(db);
        var dia = new DateOnly(2026, 9, 21);
        repo.ConsultaLancamentosParaConciliacao(dia, dia).ToQueryString().Should()
            .Contain("COALESCE").And.Contain("PrevisaoRecebimento").And.Contain("RecebimentoConfirmadoEm");
        repo.ConsultaCobrancasDoPaciente(42).ToQueryString().Should()
            .Contain("PacienteId").And.Contain("CodigoFaturamentoId").And.Contain("ORDER BY");
    }

    [Fact]
    public void Conferencia_de_enfermagem_traduz_vinculo_e_retificacoes_no_postgres()
    {
        using var db = Postgres();
        var sql = new ClinicaRepositorio(db).ConsultaEnfermagemVigenteNoHorario(42).ToQueryString();
        sql.Should().Contain("AgendamentoId").And.Contain("CanceladaEm")
            .And.Contain("NOT EXISTS").And.Contain("RetificaEvolucaoId").And.NotContain("LIMIT");
    }

    [Fact]
    public void Sessoes_da_ficha_traduzem_com_paginacao_sem_textos_do_prontuario()
    {
        using var db = Postgres();
        var sql = new ClinicaRepositorio(db).ConsultaSessoesNaFicha(42, 25, 26).ToQueryString();
        sql.Should().Contain("LIMIT").And.Contain("OFFSET").And.Contain("AgendamentoId")
            .And.Contain("CanceladaEm").And.NotContain("TextoEvolucao").And.NotContain("Conteudo");
    }

    [Fact]
    public void Historico_de_mapas_filtra_no_banco_e_nao_carrega_texto_clinico()
    {
        using var db = Postgres();
        var data = new DateOnly(2026, 9, 15);
        int? atual = 20;
        var sql = db.MapasCorporais.AsNoTracking()
            .Where(m => m.Evolucao!.PacienteId == 1 && m.Evolucao.CanceladaEm == null
                && m.Pontos.Any() && (m.Evolucao.Data < data || (m.Evolucao.Data == data
                    && (atual == null || m.EvolucaoId < atual))))
            .OrderByDescending(m => m.Evolucao!.Data).ThenByDescending(m => m.EvolucaoId).Take(30)
            .Select(m => new ResumoMapaAnterior(m.EvolucaoId, m.Evolucao!.Data, m.Pontos.Count,
                m.Evolucao.Profissional == null ? null : m.Evolucao.Profissional.Nome)).ToQueryString();
        sql.Should().Contain("LIMIT").And.Contain("CanceladaEm").And.NotContain("TextoEvolucao");
    }

    /// <summary>
    /// Contexto configurado para o Npgsql. Nunca conecta — só compila consultas.
    /// </summary>
    [Fact]
    public void Chat_da_equipe_traduz_pulso_lista_participantes_e_busca()
    {
        using var db = Postgres();
        // O pulso vai pela chave (Id > desde) e decide "é para mim" no próprio banco.
        var pulso = ChatEquipeService.ConsultaPulso(db, 7, 120, 30).ToQueryString();
        pulso.Should().Contain("EXISTS").And.Contain("ConversasEquipe").And.Contain("LIMIT");
        pulso.Should().Contain("DoSistema", "a resposta do sistema na minha conversa é para mim");
        ChatEquipeService.ConsultaParticipantes(db, "sistema:7").ToQueryString().Should().Contain("PresencasEquipe");
        // O Sistema SemDor e os pedidos à recepção (out/2026).
        SistemaEquipeService.ConsultaHorarios(db, new(2026, 10, 22), new(2026, 10, 23), 3).ToQueryString()
            .Should().Contain("Pacientes").And.Contain("Profissionais").And.Contain("LIMIT");
        SistemaEquipeService.ConsultaConfirmacoes(db, [1, 2]).ToQueryString().Should().Contain("AgendamentoId");
        PedidosRecepcaoService.ConsultaLista(db, 7, true, true, new(2026, 10, 22, 9, 0, 0)).ToQueryString().Should().Contain("EncerradoEm");
        PedidosRecepcaoService.ConsultaLista(db, 7, false, false, new(2026, 10, 22, 9, 0, 0)).ToQueryString().Should().Contain("CriadoPorId");
        AssistenteWhatsAppService.ConsultaAvisos(db, new(2026, 10, 19)).ToQueryString().Should().Contain("TelefoneWhatsApp");
        // A lista conta as não lidas no banco, a partir da leitura de cada conversa.
        var lista = ChatEquipeService.ConsultaLista(db, 7, new DateTime(2026, 1, 1), ["canal:geral"]).ToQueryString();
        lista.Should().Contain("count(*)").And.Contain("COALESCE").And.Contain("LeiturasEquipe");
        // Participantes: presença por junção e a leitura de cada um, numa consulta.
        ChatEquipeService.ConsultaParticipantes(db, "canal:recepcao").ToQueryString()
            .Should().Contain("LEFT JOIN").And.Contain("PresencasEquipe").And.Contain("LeiturasEquipe");
        ChatEquipeService.ConsultaParticipantes(db, "direta:3:7").ToQueryString().Should().Contain("PresencasEquipe");
        // A linha da conversa: o começo do texto (substring) e o tipo do documento por junção.
        var linhas = ChatEquipeService.ConsultaLinhas(db.MensagensEquipe.Where(m => m.Conversa == "canal:geral" && m.Id > 3)).ToQueryString();
        linhas.Should().Contain("LEFT JOIN").And.Contain("DocumentosClinicos").And.Contain("substring").And.Contain("length(");
        // A busca usa a MESMA expressão do índice GIN da migration — senão o índice não é usado.
        var busca = ChatEquipeService.ConsultaBusca(db, ["laudo", "lucia"], 7, ["canal:geral"], null).ToQueryString();
        busca.Should().Contain("to_tsvector('simple'").And.Contain("TextoBusca").And.Contain("@@").And.Contain("to_tsquery('simple'");
    }

    private static ClinicaDbContext Postgres()
        => new(new DbContextOptionsBuilder<ClinicaDbContext>()
            .UseNpgsql("Host=nao-conecta;Database=x;Username=u;Password=p")
            .Options);

    [Fact]
    public void Pendencias_de_conclusao_e_vinculos_sem_texto_traduzem_no_postgres()
    {
        using var db = Postgres();
        var inicio = new DateTime(2026, 9, 14);
        var fim = inicio.AddDays(1);
        var pendentes = db.Agendamentos.AsNoTracking().Include(a => a.Paciente)
            .Include(a => a.Profissional).Include(a => a.Sala)
            .Where(a => a.Status == StatusAgendamento.Agendado && a.DataHora < fim
                && (a.FimAtendimentoEm != null || (a.InicioAtendimentoEm != null && a.DataHora < inicio)))
            .ToQueryString();
        pendentes.Should().Contain("FimAtendimentoEm");
        var dia = DateOnly.FromDateTime(inicio);
        var vinculos = db.Evolucoes.AsNoTracking()
            .Where(e => e.CanceladaEm == null && e.Data >= dia && e.Data <= dia)
            .Select(e => new Evolucao { Id = e.Id, PacienteId = e.PacienteId, Data = e.Data,
                AgendamentoId = e.AgendamentoId, AtendimentoId = e.AtendimentoId,
                ProfissionalId = e.ProfissionalId }).ToQueryString();
        vinculos.Should().Contain("AgendamentoId").And.NotContain("TextoEvolucao");
    }

    [Fact]
    public void As_duas_leituras_do_vinculo_evolucao_x_atendimento_traduzem()
    {
        using var db = Postgres();

        // As evoluções de um horário sem atendimento — a COLUNA `CanceladaEm`, nunca a
        // derivada `Cancelada` (é a consulta que amarra a sessão escrita antes de concluir).
        var semAtendimento = db.Evolucoes
            .Where(e => e.AgendamentoId == 1 && e.AtendimentoId == null && e.CanceladaEm == null)
            .ToQueryString();
        semAtendimento.Should().Contain("\"AgendamentoId\"").And.Contain("\"CanceladaEm\" IS NULL");

        // Uma coluna do horário, sem os três joins de `ObterAgendamentoAsync`.
        var doHorario = db.Agendamentos.AsNoTracking()
            .Where(a => a.Id == 1)
            .Select(a => a.AtendimentoId)
            .ToQueryString();
        doHorario.Should().Contain("\"AtendimentoId\"").And.NotContain("JOIN");
    }

    /// <summary>
    /// As duas leituras do TERMO LIGADO À SESSÃO (set/2026).
    ///
    /// A primeira é o método NOVO — e a regra do projeto é que método de repositório novo
    /// que use navegação entra nesta suíte, porque a tradução acontece em RUNTIME e o
    /// SQLite dos testes não é o Postgres da clínica.
    ///
    /// A segunda é a que ganhou um <c>Include</c>: sem ele a procedência chegaria nula em
    /// produção e a linha da sessão sumiria da ficha, com o teste passando pelo fixup do
    /// EF (a lição da parcela 68).
    /// </summary>
    [Fact]
    public void As_leituras_do_termo_ligado_a_sessao_traduzem()
    {
        using var db = Postgres();

        var inicio = new DateTime(2026, 9, 8);
        var fim = new DateTime(2026, 11, 7);

        var sessoes = db.Agendamentos.AsNoTracking()
            .Include(a => a.Profissional)
            .Where(a => a.PacienteId == 1 && a.DataHora >= inicio && a.DataHora <= fim)
            .OrderBy(a => a.DataHora)
            .ToQueryString();
        sessoes.Should().Contain("\"DataHora\"").And.Contain("JOIN");

        var documentos = db.DocumentosClinicos.AsNoTracking()
            .Include(d => d.Profissional)
            .Include(d => d.Agendamento)
            .Where(d => d.PacienteId == 1)
            .OrderByDescending(d => d.Data).ThenByDescending(d => d.Id)
            .ToQueryString();
        documentos.Should().Contain("\"AgendamentoId\"");
    }

    [Fact]
    public void Historico_de_sessoes_traduz()
    {
        using var db = Postgres();

        // O GroupBy sobre constante é o jeito de pedir MIN e COUNT numa consulta só. Ele
        // traduz no SQLite; a pergunta que este teste responde é se traduz no Npgsql.
        var sql = db.Atendimentos.AsNoTracking()
            .Where(a => a.PacienteId == 1 && a.RealizadoEm != null)
            .GroupBy(_ => 1)
            .Select(g => new { Primeira = (DateOnly?)g.Min(a => a.Data), Total = g.Count() })
            .ToQueryString();

        sql.Should().Contain("min(").And.Contain("count(");
    }

    [Fact]
    public void Hipoteses_recentes_traduzem()
    {
        using var db = Postgres();

        var sql = db.Evolucoes.AsNoTracking()
            .Where(e => e.PacienteId == 1 && e.CanceladaEm == null
                        && e.HipoteseDiagnostica != null && e.HipoteseDiagnostica != "")
            .OrderByDescending(e => e.Data).ThenByDescending(e => e.Id)
            .Take(30)
            .Select(e => e.HipoteseDiagnostica!)
            .ToQueryString();

        // A projeção é o ponto: UMA coluna, não o prontuário inteiro.
        sql.Should().Contain("\"HipoteseDiagnostica\"").And.NotContain("\"TextoEvolucao\"");
    }

    [Fact]
    public void Anexos_do_paciente_traduzem_E_nao_trazem_os_BYTES()
    {
        using var db = Postgres();

        var sql = db.AnexosProntuario.AsNoTracking()
            .Where(a => a.CanceladoEm == null && a.Evolucao!.PacienteId == 1
                        && a.Evolucao.CanceladaEm == null)
            .OrderByDescending(a => a.Evolucao!.Data).ThenByDescending(a => a.CriadoEm)
            .Select(a => new AnexoDoPaciente(
                a.Id, a.EvolucaoId, a.Evolucao!.Data, a.NomeArquivo, a.Tipo,
                a.TipoConteudo, a.Tamanho, a.Descricao, a.CriadoEm))
            .ToQueryString();

        // Um laudo em PDF tem megabytes. Trazê-los para desenhar uma lista de nomes seria a
        // leitura cara que a parcela 69 já pagou uma vez.
        sql.Should().NotContain("\"Conteudo\"");
    }

    [Fact]
    public void Anamnese_do_paciente_traduz_COM_as_versoes()
    {
        using var db = Postgres();

        var sql = db.Anamneses
            .Include(a => a.Versoes)
            .Where(a => a.PacienteId == 1)
            .ToQueryString();

        // O Include é obrigatório: é a CONTAGEM das versões que numera a próxima. Sem ele a
        // contagem seria sempre zero e toda correção nasceria como "versão 1".
        sql.Should().Contain("VersoesAnamnese");
    }

    [Fact]
    public void Mapas_das_evolucoes_em_LOTE_traduzem()
    {
        using var db = Postgres();

        // O `Contains` sobre a lista de ids é o que evita um laço com `await` dentro: sem
        // ele, um relatório de quarenta sessões faria quarenta idas ao banco REMOTO para
        // montar uma folha só. Ele traduz no SQLite; a pergunta é se traduz no Npgsql.
        int[] ids = [1, 2, 3];

        var sql = db.MapasCorporais.AsNoTracking()
            .Include(m => m.Pontos)
            .Where(m => ids.Contains(m.EvolucaoId))
            .ToQueryString();

        sql.Should().Contain("PontosMapa",
            "sem o Include os pontos vêm vazios em produção — e o teste passa mesmo assim, "
            + "pelo relationship fixup do EF num DbContext compartilhado (parcela 68)");
    }

    [Fact]
    public void Sessoes_dos_pacientes_em_LOTE_traduzem()
    {
        using var db = Postgres();

        // O enriquecimento da BUSCA da carteira (parcela 88, 3ª rodada). Ele soma três
        // coisas que o SQLite aceita de olhos fechados e o Npgsql pode não aceitar: um
        // `Contains` sobre a lista de ids, um `GroupBy` por coluna e duas agregações.
        int[] ids = [1, 2, 3];

        var sql = db.Agendamentos.AsNoTracking()
            .Where(a => ids.Contains(a.PacienteId)
                        && a.Status == Clinica.Domain.Entities.StatusAgendamento.Realizado)
            .GroupBy(a => a.PacienteId)
            .Select(g => new
            {
                PacienteId = g.Key,
                Ultima = g.Max(a => a.DataHora),
                Sessoes = g.Count()
            })
            .ToQueryString();

        sql.Should().Contain("max(").And.Contain("count(");

        // ⚠️ E o agrupamento tem de acontecer no BANCO. Materializar os agendamentos para
        // contar em memória traria milhares de linhas de uma clínica com dois anos de casa
        // para produzir uma linha por paciente — o custo que a parcela 69 já pagou uma vez.
        sql.Should().Contain("GROUP BY");
    }

    /// <summary>
    /// ⚠️ O AUTOTESTE DA REDE — ela precisa ter dentes.
    ///
    /// É a regra da checagem 34: rede nova sem prova contra o caso REAL nasce cega. Este teste
    /// escreve a consulta como ela estava ANTES da correção — usando a propriedade derivada — e
    /// afirma que a compilação REPROVA. Se um dia o EF passar a traduzir isso, este teste
    /// falha e alguém relê os outros três.
    /// </summary>
    /// <summary>
    /// A pergunta "quais termos LGPD carregam finalidade" (parcela 89, 2ª rodada) usa
    /// NAVEGAÇÃO dentro do <c>Where</c> — um <c>EXISTS</c> — e projeta uma coluna só.
    ///
    /// Os dois lados importam: se o EXISTS não traduzisse, a ficha estouraria ao abrir; e
    /// se a projeção trouxesse a entidade inteira, a leitura arrastaria o
    /// <c>Desenho</c> dos itens a cada abertura de ficha.
    /// </summary>
    [Fact]
    public void Termos_lgpd_com_finalidade_traduzem_COM_exists_e_UMA_coluna()
    {
        using var db = Postgres();

        var sql = db.DocumentosClinicos.AsNoTracking()
            .Where(d => d.PacienteId == 1
                        && d.Tipo == Clinica.Domain.Entities.TipoDocumentoClinico.Consentimento
                        && d.Itens.Any(i => i.Codigo != null))
            .Select(d => d.Id)
            .ToQueryString();

        sql.Should().Contain("EXISTS");
        sql.Should().NotContain("Desenho", "a projeção é de UMA coluna — o id");
    }

    [Fact]
    public void A_rede_REPROVA_a_propriedade_derivada_que_causou_o_defeito()
    {
        using var db = Postgres();

        var consultaQuebrada = () => db.AnexosProntuario.AsNoTracking()
            .Where(a => a.CanceladoEm == null && !a.Evolucao!.Cancelada)
            .ToQueryString();

        consultaQuebrada.Should().Throw<InvalidOperationException>()
            .WithMessage("*could not be translated*");
    }

    /// <summary>
    /// A lista de Prontuários (set/2026): a projeção compila no Npgsql e NÃO arrasta os
    /// textos da evolução — meio megabyte por carga é o preço de esquecer isto.
    /// </summary>
    [Fact]
    public void Linhas_de_prontuario_traduzem_E_nao_trazem_os_textos()
    {
        using var db = Postgres();

        var sql = db.Evolucoes.AsNoTracking()
            .Where(e => e.CanceladaEm == null)
            .Select(e => new LinhaEvolucaoProntuarios(
                e.Id, e.PacienteId, e.Paciente!.Nome, e.Data, e.AgendamentoId,
                e.Agendamento == null
                    ? (Clinica.Domain.ModalidadeAtendimento?)null
                    : e.Agendamento.ModalidadePrevista,
                e.Agendamento == null ? null : e.Agendamento.ModalidadeCodigo,
                e.Agendamento == null ? null : e.Agendamento.EspecialidadeConsulta,
                e.Versoes.Count,
                e.Profissional == null ? null : e.Profissional.Nome))
            .ToQueryString();

        sql.Should().NotContain("TextoEvolucao",
            "a lista mostra cinco colunas — o prontuário inteiro fica fora do SELECT");
        sql.Should().NotContain("HistoriaDoencaAtual");
    }

    /// <summary>
    /// A lista de resultados do paciente é lida a cada abertura de tela e NÃO pode
    /// arrastar os PDFs dos laudos — é por isso que os bytes moram em tabela 1:1
    /// (o padrão do retrato do paciente; a lição da parcela 74).
    /// </summary>
    /// <summary>
    /// A Escuta pós-sessão (nov/2026): a leitura por paciente (enum como texto) e a conferência das sessões já
    /// escutadas (Contains + o filtro da escuta vigente) traduzem no Npgsql.
    /// </summary>
    [Fact]
    public void As_consultas_da_escuta_pos_sessao_traduzem_no_postgres()
    {
        using var db = Postgres();

        var pioras = db.EscutasPosSessao.AsNoTracking()
            .Where(e => e.PacienteId == 1 && e.Como == ComoEstaPaciente.Pior && e.CanceladaEm == null)
            .OrderByDescending(e => e.SessaoEm)
            .ToQueryString();
        pioras.Should().Contain("'Pior'", "o enum é gravado como TEXTO — a linha tem de ser legível em 20 anos");

        var ids = new List<int> { 1, 2 };
        var escutadas = db.EscutasPosSessao.AsNoTracking().Where(e => e.CanceladaEm == null && ids.Contains(e.AtendimentoId))
            .Select(e => e.AtendimentoId).ToQueryString();
        escutadas.Should().Contain("AtendimentoId");

        var contatos = db.ContatosAcompanhamento.AsNoTracking().Where(c => c.Canal != null && c.Em >= new DateTime(2026, 6, 1))
            .Select(c => new Clinica.Application.Abstracoes.ContatoNoTempo(c.AcompanhamentoPacienteId, c.Em)).ToQueryString();
        contatos.Should().Contain("ContatosAcompanhamento");
    }

    [Fact]
    public void A_lista_de_resultados_NAO_traz_os_bytes_do_laudo()
    {
        using var db = Postgres();

        var sql = db.ResultadosExame.AsNoTracking()
            .Where(r => r.PacienteId == 1 && r.CanceladoEm == null)
            .OrderByDescending(r => r.Data)
            .ToQueryString();

        sql.Should().Contain("ArquivoNome", "os METADADOS ficam na linha do resultado");
        sql.Should().NotContain("ArquivosResultadoExame",
            "os BYTES só são buscados por quem clica em abrir o laudo");
    }

    /// <summary>
    /// A tela de Exames (set/2026): pedidos com a contagem de resultados vigentes numa
    /// subconsulta — compila no Npgsql sem trazer a foto do paciente nem o corpo do
    /// documento.
    /// </summary>
    [Fact]
    public void Pedidos_de_exame_traduzem_com_a_contagem_de_resultados()
    {
        using var db = Postgres();

        var sql = db.DocumentosClinicos.AsNoTracking()
            .Where(d => d.Tipo == Clinica.Domain.Entities.TipoDocumentoClinico.PedidoExame)
            .Select(d => new PedidoDeExameLinha(
                d.Id, d.Numero, d.PacienteId, d.Paciente!.Nome, d.Data,
                d.Itens.OrderBy(it => it.Ordem).Select(it => it.Descricao).FirstOrDefault(),
                d.Itens.Count,
                db.ResultadosExame.Count(r => r.PedidoDocumentoId == d.Id
                    && r.CanceladoEm == null),
                d.CanceladoEm != null,
                d.Profissional == null ? null : d.Profissional.Nome))
            .ToQueryString();

        sql.Should().NotContain("FotoMiniatura",
            "o nome do paciente vem por projeção — a linha inteira dele arrastaria a miniatura");
        sql.Should().NotContain("\"Corpo\"");
    }

    [Fact]
    public void Fichas_resumidas_da_importacao_traduzem_E_nao_trazem_a_miniatura()
    {
        using var db = Postgres();

        var sql = db.Pacientes.AsNoTracking()
            .Select(p => new FichaResumida(p.Id, p.Nome, p.Documento, p.DataNascimento, p.ChaveImportacao))
            .ToQueryString();

        sql.Should().Contain("\"ChaveImportacao\"");
        sql.Should().NotContain("FotoMiniatura", "a carteira inteira é lida de uma vez — um JPEG por linha inviabilizaria");
    }

    [Fact]
    public void Chaves_de_importacao_do_prontuario_e_da_agenda_traduzem()
    {
        using var db = Postgres();

        var evolucoes = db.Evolucoes.AsNoTracking()
            .Where(e => e.ChaveImportacao != null)
            .Select(e => e.ChaveImportacao!)
            .ToQueryString();
        var agendamentos = db.Agendamentos.AsNoTracking()
            .Where(a => a.ChaveImportacao != null)
            .Select(a => a.ChaveImportacao!)
            .ToQueryString();

        // Só a coluna da chave, nunca o texto da evolução: é a consulta que roda antes de
        // cada importação, sobre a tabela inteira.
        evolucoes.Should().Contain("\"ChaveImportacao\"").And.NotContain("TextoEvolucao");
        agendamentos.Should().Contain("\"ChaveImportacao\"").And.NotContain("Observacoes");
    }

    /// <summary>
    /// Os ARQUIVOS DA FICHA (set/2026): a lista de um paciente sai SEM os bytes — eles moram
    /// na tabela 1:1, como o laudo e o retrato — e o filtro do cancelado é pela COLUNA.
    /// </summary>
    [Fact]
    public void A_lista_de_arquivos_da_ficha_NAO_traz_os_bytes()
    {
        using var db = Postgres();

        var sql = db.AnexosPaciente.AsNoTracking()
            .Where(a => a.PacienteId == 1 && a.CanceladoEm == null)
            .OrderByDescending(a => a.Data).ThenByDescending(a => a.Id)
            .ToQueryString();

        sql.Should().Contain("\"NomeArquivo\"", "os METADADOS ficam na linha");
        sql.Should().NotContain("ArquivosAnexoPaciente",
            "os BYTES só são buscados por quem clica em abrir — 756 PDFs numa ficha inviabilizariam a lista");
    }

    [Fact]
    public void Chaves_de_importacao_dos_arquivos_da_ficha_traduzem_so_a_coluna()
    {
        using var db = Postgres();

        var sql = db.AnexosPaciente.AsNoTracking()
            .Where(a => a.ChaveImportacao != null)
            .Select(a => a.ChaveImportacao!)
            .ToQueryString();

        sql.Should().Contain("\"ChaveImportacao\"").And.NotContain("\"Titulo\"");
    }

    // ---- Conciliação da agenda (parcela 93) ----

    /// <summary>
    /// A fila de horários parados junta DUAS navegações (paciente e profissional) com um
    /// filtro de enum gravado como TEXTO. É a forma que o Npgsql precisa aceitar para a
    /// tela abrir na clínica.
    /// </summary>
    [Fact]
    public void Horarios_em_aberto_vencidos_traduzem()
    {
        using var db = Postgres();

        var sql = db.Agendamentos.AsNoTracking()
            .Include(a => a.Paciente)
            .Include(a => a.Profissional)
            .Where(a => a.Status == StatusAgendamento.Agendado
                        && a.DataHora >= new DateTime(2026, 5, 1)
                        && a.DataHora < new DateTime(2026, 9, 8))
            .OrderBy(a => a.DataHora)
            .ToQueryString();

        sql.Should().Contain("LEFT JOIN", "as duas navegações viram junção");
        sql.Should().Contain("'Agendado'", "o enum é gravado como texto neste banco");
    }

    /// <summary>
    /// O ÓRFÃO filtra por <c>AtendimentoId IS NULL</c> — a COLUNA. A tentação era usar uma
    /// propriedade derivada ("SemAtendimento"), e é exatamente o defeito que esta suíte
    /// nasceu para pegar: o EF recusa membro calculado em runtime, sem quebrar o build.
    /// </summary>
    [Fact]
    public void Horarios_realizados_sem_atendimento_traduzem_pela_coluna()
    {
        using var db = Postgres();

        var sql = db.Agendamentos.AsNoTracking()
            .Include(a => a.Paciente)
            .Include(a => a.Profissional)
            .Where(a => a.Status == StatusAgendamento.Realizado
                        && a.AtendimentoId == null
                        && a.DataHora >= new DateTime(2026, 5, 1)
                        && a.DataHora < new DateTime(2026, 9, 11))
            .ToQueryString();

        sql.Should().Contain("\"AtendimentoId\" IS NULL");
        sql.Should().Contain("'Realizado'");
    }

    /// <summary>
    /// A tela de LANÇAMENTOS lê os atendimentos do período com DUAS coleções (códigos e
    /// paciente) e filtra por <c>EstornadoEm IS NULL</c> — a COLUNA, não a propriedade
    /// derivada <c>Estornado</c>, que é exatamente o membro calculado que o EF recusa em
    /// runtime sem quebrar o build.
    /// </summary>
    [Fact]
    public void Atendimentos_do_periodo_traduzem_e_excluem_estornado_pela_coluna()
    {
        using var db = Postgres();

        var sql = db.Atendimentos.AsNoTracking()
            .Include(a => a.Codigos)
            .Include(a => a.Paciente)
            .Where(a => a.Data >= new DateOnly(2026, 9, 1)
                        && a.Data <= new DateOnly(2026, 9, 30)
                        && a.EstornadoEm == null)
            .OrderByDescending(a => a.Data).ThenByDescending(a => a.Id)
            .ToQueryString();

        sql.Should().Contain("\"EstornadoEm\" IS NULL",
            "o filtro é pela coluna — `Estornado` é derivada e o EF recusaria em runtime");
        sql.Should().Contain("LEFT JOIN", "paciente e códigos viram junção");
    }

    /// <summary>
    /// O casamento "há sessão neste dia?" é um <c>Contains</c> sobre uma lista de ids mais
    /// a coleção de códigos. Uma consulta só para a fila inteira — por linha seria uma ida
    /// ao banco por horário parado, e a fila da migração tem centenas.
    /// </summary>
    [Fact]
    public void Atendimentos_de_um_conjunto_de_pacientes_traduzem()
    {
        using var db = Postgres();
        var ids = new[] { 1, 2, 3 };

        var sql = db.Atendimentos.AsNoTracking()
            .Include(a => a.Codigos)
            .Where(a => ids.Contains(a.PacienteId)
                        && a.Data >= new DateOnly(2026, 5, 1)
                        && a.Data <= new DateOnly(2026, 9, 8))
            .OrderBy(a => a.Data).ThenBy(a => a.Id)
            .ToQueryString();

        sql.Should().Contain("\"PacienteId\"");
        sql.Should().Contain("\"Codigos\"", "a coleção vem junto — é ela que conta as guias faturáveis");
    }

    /// <summary>
    /// "Quais destas sessões já tiveram fechamento?" (parcela 95) — três consultas com
    /// <c>Contains</c> sobre a lista de atendimentos do dia, uma por tabela de dinheiro.
    ///
    /// ⚠️ O que este teste protege é o filtro pela COLUNA: <c>ConsumoPacote.Cancelado</c> e
    /// <c>LancamentoFinanceiro.Ativo</c> são DERIVADAS e não mapeadas — usá-las faria o
    /// quadro da fila estourar em runtime, na clínica, com o SQLite dos testes verde.
    /// </summary>
    [Fact]
    public void Fechamentos_de_um_conjunto_de_atendimentos_traduzem()
    {
        using var db = Postgres();
        var ids = new[] { 1, 2, 3 };

        db.ConsumosPacote.AsNoTracking()
            .Where(c => c.AtendimentoId != null && ids.Contains(c.AtendimentoId!.Value)
                        && c.CanceladoEm == null)
            .Select(c => c.AtendimentoId!.Value)
            .Distinct()
            .ToQueryString()
            .Should().Contain("\"CanceladoEm\" IS NULL");

        db.Lancamentos.AsNoTracking()
            .Where(l => l.AtendimentoId != null && ids.Contains(l.AtendimentoId!.Value)
                        && l.Status != StatusLancamento.Cancelado)
            .Select(l => l.AtendimentoId!.Value)
            .Distinct()
            .ToQueryString()
            .Should().Contain("\"Status\"");

        db.MovimentosEstoque.AsNoTracking()
            .Where(m => m.AtendimentoId != null && ids.Contains(m.AtendimentoId!.Value))
            .Select(m => m.AtendimentoId!.Value)
            .Distinct()
            .ToQueryString()
            .Should().Contain("\"AtendimentoId\"");
    }

    // ==================== Agenda: próximos horários (set/2026) ====================

    [Fact]
    public void Proximos_horarios_do_paciente_traduzem_com_profissional_e_sala()
    {
        using var db = Postgres();
        var agora = new DateTime(2026, 9, 10, 8, 0, 0);

        var sql = db.Agendamentos.AsNoTracking()
            .Include(a => a.Profissional)
            .Include(a => a.Sala)
            .Where(a => a.PacienteId == 1
                        && a.Status == StatusAgendamento.Agendado
                        && a.DataHora >= agora)
            .OrderBy(a => a.DataHora)
            .Take(5)
            .ToQueryString();

        sql.Should().Contain("LEFT JOIN \"Profissionais\"").And.Contain("LIMIT");
    }

    [Fact]
    public void Horarios_de_um_profissional_no_periodo_traduzem_sem_arrastar_navegacao()
    {
        using var db = Postgres();
        var inicio = new DateTime(2026, 9, 14);
        var fim = inicio.AddDays(60);

        var sql = db.Agendamentos.AsNoTracking()
            .Where(a => a.ProfissionalId == 7 && a.DataHora >= inicio && a.DataHora <= fim)
            .OrderBy(a => a.DataHora)
            .ToQueryString();

        // A busca de vagas lê só hora, duração e status: nenhum JOIN pode entrar aqui.
        sql.Should().Contain("\"ProfissionalId\"").And.NotContain("JOIN");
    }

    /// <summary>
    /// A trava de consulta do convênio (nov/2026): as consultas do paciente pelo convênio, com o
    /// número do atendimento pela navegação — e as filas das mensagens da liberação.
    /// </summary>
    [Fact]
    public void Consultas_para_a_trava_e_as_filas_da_liberacao_traduzem()
    {
        using var db = Postgres();
        var sql = new ClinicaRepositorio(db)
            .ConsultaParaTravaDoPaciente(7, new DateTime(2026, 11, 1), new DateTime(2026, 12, 1)).ToQueryString();
        sql.Should().Contain("\"Particular\"").And.Contain("\"ModalidadePrevista\"").And.Contain("\"Numero\"");

        var fila = new LiberacaoDeTravaService(db, null!, () => new DateTime(2026, 11, 10))
            .Fila().ToQueryString();
        fila.Should().Contain("\"TratadoEm\" IS NULL").And.Contain("\"Modelo\"");
    }

    /// <summary>A leitura do intervalo por especialidade da cobertura do convênio (nov/2026).</summary>
    [Fact]
    public void Consultas_da_cobertura_do_convenio_traduzem()
    {
        using var db = Postgres();
        var sql = new ClinicaRepositorio(db)
            .ConsultaDaCoberturaDoPaciente(7, new DateTime(2026, 11, 1), new DateTime(2026, 12, 1)).ToQueryString();
        sql.Should().Contain("\"Particular\"").And.Contain("\"EspecialidadeConsultaCodigo\"").And.Contain("\"EspecialidadeConsulta\"");
    }

    /// <summary>
    /// A conciliação do PARTICULAR (set/2026): três subconsultas (códigos, lançamentos,
    /// consumos) e a projeção do TIPO do primeiro código. É o tipo de expressão em que o
    /// SQLite dos testes e o Npgsql da clínica mais divergem — e a tela que a lê é a que
    /// afirma "está tudo pago".
    /// </summary>
    [Fact]
    public void Sessoes_particulares_sem_receita_traduzem()
    {
        using var db = Postgres();

        var sql = db.Atendimentos.AsNoTracking()
            .Where(a => a.RealizadoEm != null && a.EstornadoEm == null)
            .Where(a => a.Codigos.Any() && !a.Codigos.Any(c => c.Status != StatusCodigo.NaoAplicavel))
            .Where(a => !db.Lancamentos.Any(l => l.AtendimentoId == a.Id
                                                && l.Tipo == TipoLancamento.Entrada
                                                && l.Status != StatusLancamento.Cancelado))
            .Where(a => !db.ConsumosPacote.Any(c => c.AtendimentoId == a.Id && c.CanceladoEm == null))
            .Where(a => a.Data >= new DateOnly(2026, 9, 1) && a.Data <= new DateOnly(2026, 9, 30))
            .OrderBy(a => a.Data).ThenBy(a => a.Id)
            .Select(a => new SessaoSemReceita(
                a.Id, a.PacienteId, a.Paciente!.Nome, a.Data, a.Modalidade, a.ModalidadeCodigo,
                a.EspecialidadeConsulta, a.EspecialidadeConsultaCodigo,
                a.Paciente.Convenio, a.Paciente.ConvenioCodigo,
                a.Codigos.OrderBy(c => c.Id).Select(c => c.Tipo).First(), a.Particular,
                db.Agendamentos.Where(g => g.AtendimentoId == a.Id)
                    .OrderByDescending(g => g.Id).Select(g => g.ProfissionalId).FirstOrDefault()))
            .ToQueryString();

        sql.Should().Contain("\"RealizadoEm\" IS NOT NULL")
            .And.Contain("\"EstornadoEm\" IS NULL")
            .And.Contain("\"AtendimentoId\"");
    }

    /// <summary>A busca por número (do atendimento ou da guia) e o dinheiro do detalhe (sessão OU guia).</summary>
    [Fact]
    public void Busca_por_numero_e_dinheiro_do_detalhe_do_atendimento_traduzem()
    {
        using var db = Postgres();
        var t = "2026-0004";
        int? id = null;

        var busca = db.Atendimentos.AsNoTracking()
            .Include(a => a.Codigos).Include(a => a.Paciente)
            .Where(a => (a.Numero != null && a.Numero.Contains(t))
                        || (a.Numero == null && id != null && a.Id == id)
                        || a.Codigos.Any(c => c.NumeroGuiaReal != null && c.NumeroGuiaReal.Contains(t)))
            .OrderByDescending(a => a.Data).ThenByDescending(a => a.Id).Take(50)
            .ToQueryString();
        busca.Should().Contain("\"NumeroGuiaReal\"").And.Contain("LIMIT");

        var codigos = new List<int> { 1, 2 };
        var dinheiro = db.Lancamentos.AsNoTracking()
            .Where(l => l.AtendimentoId == 7
                        || (l.CodigoFaturamentoId != null && codigos.Contains(l.CodigoFaturamentoId.Value)))
            .OrderBy(l => l.Data).ThenBy(l => l.Id)
            .ToQueryString();
        dinheiro.Should().Contain("\"CodigoFaturamentoId\"");
    }

    /// <summary>Os lançamentos que pagam uma lista de pacotes — o `Contains` sobre a FK nova.</summary>
    [Fact]
    public void Lancamentos_dos_pacotes_traduzem()
    {
        using var db = Postgres();
        var ids = new List<int> { 1, 2 };

        var sql = db.Lancamentos.AsNoTracking()
            .Where(l => l.PacotePacienteId != null && ids.Contains(l.PacotePacienteId.Value))
            .OrderBy(l => l.DataVencimento).ThenBy(l => l.Id)
            .ToQueryString();

        sql.Should().Contain("\"PacotePacienteId\"");
    }
    [Fact]
    public void Receita_por_atendimento_traduz_navegacao_e_subconsulta_do_profissional()
    {
        using var db = Postgres();
        var sql = new ClinicaRepositorio(db).ConsultaReceitaPorAtendimento(new(2026, 10, 1), new(2026, 10, 31)).ToQueryString();
        sql.Should().Contain("\"DataPagamento\"").And.Contain("\"ProfissionalId\"").And.Contain("\"EstornadoEm\"");
        sql.Should().NotContain("FotoMiniatura");
    }

    [Fact]
    public void Contatos_e_sms_do_canal_traduzem()
    {
        using var db = Postgres();
        db.Contatos.Where(c => c.Tipo == Clinica.Domain.Entities.TipoContato.ConfirmacaoSessao
                               && c.TokenResposta != null && c.Status == Clinica.Domain.Entities.StatusContato.Enviado)
            .ToQueryString().Should().Contain("\"TokenResposta\"");
        var ids = new List<int> { 1, 2 };
        db.Pacientes.AsNoTracking().Where(p => ids.Contains(p.Id))
            .Select(p => new PacienteParaContato(p.Id, p.Nome, p.Telefone, p.ConvenioCodigo, p.Convenio))
            .ToQueryString().Should().NotContain("FotoMiniatura");
        db.MensagensSms.Where(m => m.ChaveIdempotencia == "CONF:1").ToQueryString().Should().Contain("ChaveIdempotencia");
    }

    /// <summary>
    /// As respostas dos pacientes no sino (out/2026): navegação ao agendamento, ao paciente e
    /// ao profissional, com <c>??</c> entre duas COLUNAS (NomeCurto ?? Nome — coalescência de
    /// escalar, que traduz; a de ENTIDADE não traduziria) e o booleano "pede resposta" (o link do
    /// SMS antigo OU o remetente do lembrete automático da ponte, 25/10).
    /// </summary>
    [Fact]
    public void Contatos_para_avisos_de_confirmacao_traduzem_sem_foto()
    {
        using var db = Postgres();
        var sql = new ClinicaRepositorio(db).ConsultaContatosParaAvisosDeConfirmacao(
            new DateTime(2026, 10, 19, 8, 0, 0), new DateTime(2026, 10, 21, 0, 0, 0)).ToQueryString();
        sql.Should().Contain("\"DataHora\"").And.Contain("COALESCE").And.Contain("\"TokenResposta\"")
            .And.Contain("\"EnviadoPor\"").And.Contain("ORDER BY");
        sql.Should().NotContain("FotoMiniatura");
    }

    [Fact]
    public void Fila_do_web_service_TISS_traduz_sem_os_xml()
    {
        using var db = Postgres();
        var agora = new DateTime(2026, 11, 12, 9, 0, 0);
        var sql = new ClinicaRepositorio(db).ConsultaTransacoesTissReservaveis(agora, agora.AddMinutes(-5), 10).ToQueryString();
        sql.Should().Contain("\"TransacoesTiss\"").And.Contain("\"ProximaTentativaEm\"").And.Contain("ORDER BY").And.Contain("LIMIT");
        sql.Should().NotContain("XmlEnviado").And.NotContain("XmlRecebido");
    }

    [Fact]
    public void Consultas_do_limite_de_chamadas_TISS_traduzem_sem_os_xml()
    {
        using var db = Postgres();
        var repo = new ClinicaRepositorio(db);
        var dia = new DateTime(2026, 11, 16);

        var idas = repo.ConsultaIdasDeElegibilidadeTiss("Petrobras", dia, dia.AddDays(1), 7).Select(t => t.Tentativas).ToQueryString();
        var reaproveitavel = repo.ConsultaElegibilidadeTissReaproveitavel("Petrobras", "000123456789", dia, dia.AddDays(1)).ToQueryString();

        idas.Should().Contain("\"EnvioIniciadoEm\"").And.Contain("\"Tentativas\"").And.NotContain("XmlEnviado");
        reaproveitavel.Should().Contain("\"NumeroCarteira\"").And.Contain("\"ProcessadaEm\"").And.Contain("LIMIT")
            .And.NotContain("XmlEnviado").And.NotContain("XmlRecebido");
    }

    [Fact]
    public void A_duplicidade_da_guia_no_envio_traduz_numa_ida_so_com_numeros()
    {
        using var db = Postgres();

        var sql = new ClinicaRepositorio(db).ConsultaGuiasIguaisJaEnviadas("000123456789", "10101012", new DateOnly(2026, 11, 3), [1, 2]).ToQueryString();

        sql.Should().Contain("\"TransacoesTissGuias\"").And.Contain("\"GuiasTissConsulta\"").And.Contain("EXISTS").And.Contain("DISTINCT")
            .And.NotContain("XmlEnviado").And.NotContain("XmlRecebido");
    }

    [Fact]
    public void Autorizacoes_dos_horarios_do_dia_traduzem_numa_ida()
    {
        using var db = Postgres();

        var sql = new ClinicaRepositorio(db).ConsultaAutorizacoesDosAgendamentos([1, 2, 3]).ToQueryString();

        sql.Should().Contain("\"AutorizacoesTiss\"").And.Contain("\"AgendamentoId\"").And.NotContain("JOIN");
    }

    [Fact]
    public void Elegibilidades_do_dia_para_a_agenda_traduzem_numa_ida_sem_os_xml()
    {
        using var db = Postgres();
        var dia = new DateTime(2026, 11, 17);

        var sql = new ClinicaRepositorio(db).ConsultaElegibilidadesTissDoDia(dia, dia.AddDays(1)).ToQueryString();

        sql.Should().Contain("\"TransacoesTiss\"").And.Contain("\"PedidoEm\"").And.Contain("\"ProcessadaEm\"").And.Contain("ORDER BY")
            .And.NotContain("XmlEnviado").And.NotContain("XmlRecebido");
    }

    [Fact]
    public void Consultas_do_envio_em_lote_TISS_traduzem_no_postgres()
    {
        using var db = Postgres();
        var repo = new ClinicaRepositorio(db);

        var daGuia = repo.ConsultaTransacoesTissDaGuia(7).ToQueryString();
        var itens = repo.ConsultaItensDeEnvioTissDasGuias([7, 8]).ToQueryString();
        var aBaixar = repo.ConsultaGuiasTissRecebidasSemBaixa(3).ToQueryString();

        daGuia.Should().Contain("EXISTS").And.Contain("\"TransacoesTissGuias\"").And.NotContain("XmlEnviado");
        itens.Should().Contain("\"TransacoesTissGuias\"").And.Contain("JOIN").And.NotContain("XmlRecebido");
        aBaixar.Should().Contain("\"Codigos\"").And.Contain("\"DataBaixa\" IS NULL").And.Contain("\"Protocolo\"").And.Contain("ORDER BY");
    }

    [Theory]
    [InlineData("Petrobras")]            // embutido: casa também pela família, com o código nulo
    [InlineData("OperadoraCadastrada")]  // cadastrado pela clínica: só pelo código
    public void Guias_prontas_para_envio_TISS_traduzem_no_postgres(string convenio)
    {
        using var db = Postgres();

        var sql = new ClinicaRepositorio(db).ConsultaGuiasTissProntasParaEnvio(convenio, 50).ToQueryString();

        sql.Should().Contain("\"GuiasTissConsulta\"").And.Contain("\"Pacientes\"").And.Contain("NOT EXISTS")
            .And.Contain("\"TransacoesTissGuias\"").And.Contain("\"DataBaixa\" IS NULL").And.Contain("LIMIT");
        sql.Should().NotContain("FotoMiniatura");
    }
    [Fact]
    public void Leituras_do_repasse_por_guia_recebida_traduzem_no_postgres()
    {
        using var db = Postgres();
        var repo = new ClinicaRepositorio(db);
        var ate = new DateOnly(2026, 9, 30);

        var guias = repo.ConsultaReceitasDeGuiaParaRepasse(new DateOnly(2026, 1, 1), ate).ToQueryString();
        var particulares = repo.ConsultaReceitasParticularesParaRepasse(null, ate).ToQueryString();
        var estornos = repo.ConsultaCreditosRepasseSemReceita().ToQueryString();
        var aguardando = repo.ConsultaGuiasBaixadasSemRecebimento(new DateOnly(2025, 10, 1), ate).ToQueryString();

        guias.Should().Contain("\"ItensRepasse\"").And.Contain("NOT EXISTS").And.Contain("COALESCE").And.Contain("\"Lotes");
        particulares.Should().Contain("\"ItensRepasse\"").And.Contain("\"Codigos\"").And.Contain("\"EstornadoEm\" IS NULL");
        estornos.Should().Contain("\"ItemEstornadoId\"").And.Contain("\"Lancamentos").And.Contain("\"Atendimentos\"");
        aguardando.Should().Contain("\"DataBaixa\"").And.Contain("EXISTS").And.Contain("ORDER BY");
    }
    [Theory]
    [InlineData(SituacaoNoRelatorioRepasse.ConferidosEPagos)]
    [InlineData(SituacaoNoRelatorioRepasse.SoPagos)]
    [InlineData(SituacaoNoRelatorioRepasse.SoAPagar)]
    [InlineData(SituacaoNoRelatorioRepasse.IncluirCancelados)]
    public void Relatorio_de_repasse_traduz_todos_os_filtros_no_postgres(SituacaoNoRelatorioRepasse situacao)
    {
        using var db = Postgres();
        var sql = new ClinicaRepositorio(db).ConsultaRelatorioRepasse(new FiltroRelatorioRepasse(
            new DateOnly(2026, 9, 1), new DateOnly(2026, 11, 1), 3, "Amil", situacao, "José")).ToQueryString();

        sql.Should().Contain("\"ItensRepasse\"").And.Contain("\"RepassesFechamentos\"").And.Contain("\"Competencia\"")
            .And.Contain("\"ProfissionalId\"").And.Contain("\"ConvenioCodigo\"").And.Contain("LIKE").And.Contain("lower(");
        if (situacao != SituacaoNoRelatorioRepasse.IncluirCancelados) sql.Should().Contain("\"CanceladoEm\" IS NULL");
    }
}
