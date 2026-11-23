-- Tabela `pacsimg`: dados FICTÍCIOS para teste (nenhum dado real).

CREATE TABLE `pacsimg` (
  `codimg` int unsigned NOT NULL AUTO_INCREMENT,
  `codp` int DEFAULT NULL,
  `codu` int DEFAULT NULL,
  `datacad` date DEFAULT NULL,
  `endimg` varchar(200) CHARACTER SET utf8mb4 COLLATE utf8mb4_general_ci NOT NULL,
  `legenda` varchar(200) CHARACTER SET utf8mb4 COLLATE utf8mb4_general_ci DEFAULT NULL,
  `dicom` varchar(30) CHARACTER SET utf8mb4 COLLATE utf8mb4_general_ci DEFAULT NULL,
  `codConsulta` int DEFAULT '0',
  `idalbum` int DEFAULT '0',
  `deleted` enum('true','false') COLLATE utf8mb4_general_ci DEFAULT 'false',
  `thumbnail` varchar(200) CHARACTER SET utf8mb4 COLLATE utf8mb4_general_ci DEFAULT '',
  `flag_migracao` enum('true','false') CHARACTER SET utf8mb4 COLLATE utf8mb4_general_ci DEFAULT 'false',
  `data_migracao` datetime DEFAULT NULL,
  `idgc_tea_vinc_programa_paciente` int DEFAULT '0',
  `origem` varchar(255) COLLATE utf8mb4_general_ci DEFAULT '',
  `id_ampli_saude` varchar(24) COLLATE utf8mb4_general_ci DEFAULT NULL,
  `show_with_patient` enum('true','false') COLLATE utf8mb4_general_ci DEFAULT 'false',
  PRIMARY KEY (`codimg`),
  KEY `codp` (`codp`),
  KEY `codConsulta` (`codConsulta`),
  KEY `idalbum` (`idalbum`)
) ENGINE=InnoDB AUTO_INCREMENT=1036 DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_general_ci;

LOCK TABLES `pacsimg` WRITE;
INSERT INTO `pacsimg` VALUES
(1,1,1000001,'2025-03-10','img-1.jpg','','0',0,NULL,'false',NULL,NULL,NULL,NULL,NULL,NULL,NULL);
UNLOCK TABLES;
