-- Tabela `documentosprescricoes`: dados FICTÍCIOS para teste (nenhum dado real).

CREATE TABLE `documentosprescricoes` (
  `id` int NOT NULL AUTO_INCREMENT,
  `codcon` int DEFAULT NULL,
  `docpresc` int DEFAULT NULL,
  `conteudo` longtext CHARACTER SET utf8mb4 COLLATE utf8mb4_general_ci,
  `flag_migracao` enum('true','false') CHARACTER SET utf8mb4 COLLATE utf8mb4_general_ci DEFAULT 'false',
  `data_migracao` datetime DEFAULT NULL,
  `data_created` datetime DEFAULT NULL,
  `codd` int DEFAULT NULL,
  PRIMARY KEY (`id`),
  KEY `codcon` (`codcon`)
) ENGINE=InnoDB AUTO_INCREMENT=4616 DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_general_ci;

LOCK TABLES `documentosprescricoes` WRITE;
INSERT INTO `documentosprescricoes` VALUES
(1,501,2,'<p>Uso oral</p><ol><li>Remédio Fictício 500 mg; 1 comprimido de 8/8 h</li><li>Outro Fictício</li></ol>',NULL,NULL,'2025-03-10 09:20:00',NULL),
(2,501,1,'<p>Atesto, para fins fictícios, que o paciente esteve em consulta.</p>',NULL,NULL,NULL,5),
(3,999,2,'<p>Consulta que não existe</p>',NULL,NULL,NULL,NULL);
UNLOCK TABLES;
