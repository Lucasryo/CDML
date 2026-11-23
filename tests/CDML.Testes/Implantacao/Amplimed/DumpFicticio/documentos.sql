-- Tabela `documentos`: dados FICTÍCIOS para teste (nenhum dado real).

CREATE TABLE `documentos` (
  `codd` int unsigned NOT NULL AUTO_INCREMENT,
  `nome` varchar(100) CHARACTER SET utf8mb4 COLLATE utf8mb4_general_ci NOT NULL,
  `conteudo` longtext CHARACTER SET utf8mb4 COLLATE utf8mb4_general_ci,
  `medaces` varchar(200) CHARACTER SET utf8mb4 COLLATE utf8mb4_general_ci DEFAULT NULL,
  `medical_record_id` int DEFAULT NULL,
  `categoria` varchar(100) CHARACTER SET utf8mb4 COLLATE utf8mb4_general_ci DEFAULT NULL,
  `registrou` int DEFAULT NULL,
  `nomecodu` varchar(100) CHARACTER SET utf8mb4 COLLATE utf8mb4_general_ci DEFAULT NULL,
  `flag_migracao` enum('true','false') CHARACTER SET utf8mb4 COLLATE utf8mb4_general_ci DEFAULT 'false',
  `data_migracao` datetime DEFAULT NULL,
  `data_cadastro` datetime DEFAULT CURRENT_TIMESTAMP,
  `data_edicao` datetime DEFAULT NULL ON UPDATE CURRENT_TIMESTAMP,
  `codu_update` int DEFAULT NULL,
  `exam_model` enum('true','false') CHARACTER SET utf8mb4 COLLATE utf8mb4_general_ci DEFAULT 'false',
  `active` tinyint(1) DEFAULT '1',
  `tipo_documento` varchar(64) COLLATE utf8mb4_general_ci DEFAULT NULL,
  `id_tipo_documento` int DEFAULT NULL,
  `validado_ia` tinyint(1) DEFAULT '0',
  PRIMARY KEY (`codd`)
) ENGINE=InnoDB AUTO_INCREMENT=29 DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_general_ci;

LOCK TABLES `documentos` WRITE;
INSERT INTO `documentos` VALUES
(5,'Atestado Fictício','<p>Modelo</p>',NULL,NULL,NULL,NULL,NULL,NULL,NULL,NULL,NULL,NULL,NULL,NULL,NULL,NULL,NULL);
UNLOCK TABLES;
