-- Tabela `convenios`: dados FICTÍCIOS para teste (nenhum dado real).

CREATE TABLE `convenios` (
  `codconvenio` int unsigned NOT NULL AUTO_INCREMENT,
  `nome` varchar(100) CHARACTER SET utf8mb4 COLLATE utf8mb4_general_ci NOT NULL,
  `dias_retorno` int DEFAULT NULL,
  `registroans` varchar(60) CHARACTER SET utf8mb4 COLLATE utf8mb4_general_ci DEFAULT NULL,
  `cidade` varchar(60) CHARACTER SET utf8mb4 COLLATE utf8mb4_general_ci DEFAULT NULL,
  `limiteDiario` int DEFAULT NULL,
  `convenioAtivo` varchar(7) CHARACTER SET utf8mb4 COLLATE utf8mb4_general_ci DEFAULT 'true',
  `quemAtende` varchar(2000) CHARACTER SET utf8mb4 COLLATE utf8mb4_general_ci DEFAULT '|0|',
  `configTISS` text CHARACTER SET utf8mb4 COLLATE utf8mb4_general_ci,
  `numeracaotiss` text CHARACTER SET utf8mb4 COLLATE utf8mb4_general_ci,
  `logotipo` varchar(250) CHARACTER SET utf8mb4 COLLATE utf8mb4_general_ci DEFAULT NULL,
  `tabelaprocs` int DEFAULT NULL,
  `tabelaopme` int DEFAULT NULL,
  `codu_bloqueado` int DEFAULT '0',
  `edita_procedimento` enum('true','false') CHARACTER SET utf8mb4 COLLATE utf8mb4_general_ci DEFAULT 'false',
  `flag_migracao` enum('true','false') CHARACTER SET utf8mb4 COLLATE utf8mb4_general_ci DEFAULT 'false',
  `data_migracao` datetime DEFAULT NULL,
  `data_cadastro` datetime DEFAULT CURRENT_TIMESTAMP,
  `data_edicao` datetime DEFAULT NULL ON UPDATE CURRENT_TIMESTAMP,
  `codu_update` int DEFAULT NULL,
  `exige_carteirinha` enum('true','false') CHARACTER SET utf8mb4 COLLATE utf8mb4_general_ci NOT NULL DEFAULT 'false',
  `considera_prof_retorno` enum('true','false') CHARACTER SET utf8mb4 COLLATE utf8mb4_general_ci DEFAULT 'false',
  PRIMARY KEY (`codconvenio`)
) ENGINE=InnoDB AUTO_INCREMENT=4 DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_general_ci;

LOCK TABLES `convenios` WRITE;
INSERT INTO `convenios` VALUES
(1,'PARTICULAR',NULL,'000000',NULL,NULL,'true',NULL,NULL,NULL,NULL,NULL,NULL,NULL,NULL,NULL,NULL,NULL,NULL,NULL,NULL,NULL),
(2,'Convênio Fictício Alfa',NULL,'990001',NULL,NULL,'true',NULL,NULL,NULL,NULL,NULL,NULL,NULL,NULL,NULL,NULL,NULL,NULL,NULL,NULL,NULL),
(3,'Convênio Fictício Beta',NULL,'000000',NULL,NULL,'true',NULL,NULL,NULL,NULL,NULL,NULL,NULL,NULL,NULL,NULL,NULL,NULL,NULL,NULL,NULL);
UNLOCK TABLES;
