-- Tabela `pacsdoc`: dados FICTÍCIOS para teste (nenhum dado real).

CREATE TABLE `pacsdoc` (
  `coddoc` int NOT NULL AUTO_INCREMENT,
  `codp` int DEFAULT NULL,
  `codu` int DEFAULT NULL,
  `datacad` varchar(10) CHARACTER SET utf8mb4 COLLATE utf8mb4_general_ci DEFAULT NULL,
  `enddoc` varchar(200) CHARACTER SET utf8mb4 COLLATE utf8mb4_general_ci DEFAULT NULL,
  `nomedoc` varchar(200) CHARACTER SET utf8mb4 COLLATE utf8mb4_general_ci DEFAULT NULL,
  `legenda` varchar(200) CHARACTER SET utf8mb4 COLLATE utf8mb4_general_ci DEFAULT NULL,
  `codConsulta` int DEFAULT NULL,
  `deleted` varchar(6) CHARACTER SET utf8mb4 COLLATE utf8mb4_general_ci DEFAULT 'false',
  `flag_migracao` enum('true','false') CHARACTER SET utf8mb4 COLLATE utf8mb4_general_ci DEFAULT 'false',
  `data_migracao` datetime DEFAULT NULL,
  `idgc_tea_vinc_programa_paciente` int DEFAULT '0',
  `origem` varchar(255) COLLATE utf8mb4_general_ci DEFAULT '',
  `id_ampli_saude` varchar(24) COLLATE utf8mb4_general_ci DEFAULT NULL,
  `show_with_patient` enum('true','false') COLLATE utf8mb4_general_ci DEFAULT 'false',
  PRIMARY KEY (`coddoc`)
) ENGINE=InnoDB AUTO_INCREMENT=96 DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_general_ci;

LOCK TABLES `pacsdoc` WRITE;
INSERT INTO `pacsdoc` VALUES
(1,1,1000001,'2025-03-10','https://exemplo.invalid/arquivos/doc-1.pdf','laudo-ficticio.pdf','',0,'false',NULL,NULL,NULL,NULL,NULL,NULL),
(2,1,1000001,'2025-03-10','doc-2.pdf','apagado.pdf','',0,'true',NULL,NULL,NULL,NULL,NULL,NULL),
(3,1,1000001,'2025-03-10','nao-veio.pdf','nao-veio.pdf','',0,'false',NULL,NULL,NULL,NULL,NULL,NULL);
UNLOCK TABLES;
