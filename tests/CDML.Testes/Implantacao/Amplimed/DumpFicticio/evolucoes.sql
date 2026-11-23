-- Tabela `evolucoes`: dados FICTÍCIOS para teste (nenhum dado real).

CREATE TABLE `evolucoes` (
  `id` int NOT NULL AUTO_INCREMENT,
  `start` timestamp NOT NULL DEFAULT CURRENT_TIMESTAMP,
  `end` timestamp NULL DEFAULT NULL,
  `codu` int NOT NULL,
  `codp` int unsigned NOT NULL,
  `codproc` int unsigned NOT NULL,
  `codplano` int DEFAULT NULL,
  `codcon` int unsigned DEFAULT NULL,
  `codconvenio` int unsigned DEFAULT NULL,
  `prontuario_rapido` tinyint(1) DEFAULT '0',
  PRIMARY KEY (`id`),
  KEY `evolucoes_FK_consulta` (`codcon`),
  KEY `evolucoes_FK_pacientes` (`codp`),
  KEY `evolucoes_FK_procedimentos` (`codproc`),
  KEY `evolucoes_FK_convenios` (`codconvenio`),
  KEY `evolucoes_FK_planosConvenios` (`codplano`),
  KEY `evolucoes_FK_usuarios` (`codu`)
) ENGINE=InnoDB AUTO_INCREMENT=126 DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_general_ci;

LOCK TABLES `evolucoes` WRITE;
INSERT INTO `evolucoes` VALUES
(1,'2025-03-10 09:00:00','2025-03-10 09:30:00',1000001,1,1,NULL,501,NULL,NULL);
UNLOCK TABLES;
