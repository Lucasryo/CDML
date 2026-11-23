-- Tabela `tiss_autorizacoes_proc`: dados FICTÍCIOS para teste (nenhum dado real).

CREATE TABLE `tiss_autorizacoes_proc` (
  `id` int NOT NULL AUTO_INCREMENT,
  `id_guia` int NOT NULL,
  `id_pedido` int DEFAULT '0',
  `codtabela` varchar(20) CHARACTER SET utf8mb4 COLLATE utf8mb4_general_ci NOT NULL,
  `codpro` varchar(20) CHARACTER SET utf8mb4 COLLATE utf8mb4_general_ci NOT NULL,
  `descpro` text CHARACTER SET utf8mb4 COLLATE utf8mb4_general_ci,
  `quantia_sol` int DEFAULT '0',
  `quantia_aut` int DEFAULT '0',
  `status_sol` enum('0','1','2','3','4','5','6','7') CHARACTER SET utf8mb4 COLLATE utf8mb4_general_ci DEFAULT '0',
  `motivo_negado` varchar(500) CHARACTER SET utf8mb4 COLLATE utf8mb4_general_ci DEFAULT NULL,
  `id_tabela_proc` int DEFAULT '0',
  `tipo_tabela_proc` varchar(10) CHARACTER SET utf8mb4 COLLATE utf8mb4_general_ci DEFAULT '',
  `codcon` int DEFAULT NULL,
  `exec_local` enum('true','false') CHARACTER SET utf8mb4 COLLATE utf8mb4_general_ci DEFAULT 'false',
  `guia_gerada` enum('true','false') CHARACTER SET utf8mb4 COLLATE utf8mb4_general_ci DEFAULT 'false',
  `mensagem` varchar(500) CHARACTER SET utf8mb4 COLLATE utf8mb4_general_ci DEFAULT '',
  `grupo` varchar(30) CHARACTER SET utf8mb4 COLLATE utf8mb4_general_ci DEFAULT '',
  `codorc` int DEFAULT '0',
  `indicacao_clinica` enum('true','false') CHARACTER SET utf8mb4 COLLATE utf8mb4_general_ci DEFAULT 'false',
  `obrigatoriedade_justificativa` enum('true','false') CHARACTER SET utf8mb4 COLLATE utf8mb4_general_ci DEFAULT 'false',
  `obrigatoriedade_anexo` enum('true','false') CHARACTER SET utf8mb4 COLLATE utf8mb4_general_ci DEFAULT 'false',
  `justificativa_reincidencia` text CHARACTER SET utf8mb4 COLLATE utf8mb4_general_ci,
  `indicacao_clinica_individual` text CHARACTER SET utf8mb4 COLLATE utf8mb4_general_ci,
  `cor_exame` varchar(10) CHARACTER SET utf8mb4 COLLATE utf8mb4_general_ci DEFAULT '#955FE0',
  `codu_deleted` int DEFAULT NULL,
  `deleted` datetime DEFAULT NULL,
  `data_agendamento` datetime DEFAULT NULL,
  `autorizacao_futura` enum('true','false') CHARACTER SET utf8mb4 COLLATE utf8mb4_general_ci DEFAULT 'false',
  `data_execucao_agendamento` date DEFAULT NULL,
  `executado_agendamento` enum('true','false') CHARACTER SET utf8mb4 COLLATE utf8mb4_general_ci DEFAULT 'false',
  PRIMARY KEY (`id`),
  KEY `id_guia` (`id_guia`),
  KEY `id_pedido` (`id_pedido`),
  KEY `codcon` (`codcon`),
  KEY `codorc` (`codorc`)
) ENGINE=InnoDB AUTO_INCREMENT=4025 DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_general_ci;

LOCK TABLES `tiss_autorizacoes_proc` WRITE;
INSERT INTO `tiss_autorizacoes_proc` VALUES
(1,0,3,'22','40301630','Hemograma fictício',1,NULL,'0',NULL,NULL,NULL,501,NULL,NULL,NULL,NULL,NULL,'true',NULL,NULL,NULL,'Controle fictício anual',NULL,NULL,NULL,NULL,NULL,NULL,NULL),
(2,0,3,'22','40302040','Glicemia fictícia',2,NULL,'0',NULL,NULL,NULL,501,NULL,NULL,NULL,NULL,NULL,'false',NULL,NULL,NULL,NULL,NULL,NULL,NULL,NULL,NULL,NULL,NULL),
(3,0,1,'22','40304361','Exame Fictício Com Resultado',1,NULL,'0',NULL,NULL,NULL,501,NULL,NULL,NULL,NULL,NULL,'false',NULL,NULL,NULL,NULL,NULL,NULL,NULL,NULL,NULL,NULL,NULL),
(4,77,0,'22','10101012','Consulta de guia fictícia sem pedido',1,NULL,'0',NULL,NULL,NULL,501,NULL,NULL,NULL,NULL,NULL,'false',NULL,NULL,NULL,NULL,NULL,NULL,NULL,NULL,NULL,NULL,NULL),
(5,0,3,'22','40309999','Exame fictício apagado',1,NULL,'0',NULL,NULL,NULL,501,NULL,NULL,NULL,NULL,NULL,'false',NULL,NULL,NULL,NULL,NULL,NULL,'2025-03-11 10:00:00',NULL,NULL,NULL,NULL);
UNLOCK TABLES;
