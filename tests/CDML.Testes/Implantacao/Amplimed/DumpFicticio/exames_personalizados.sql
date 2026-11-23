-- Tabela `exames_personalizados`: dados FICTÍCIOS para teste (nenhum dado real).

CREATE TABLE `exames_personalizados` (
  `id` int NOT NULL AUTO_INCREMENT,
  `codu` int NOT NULL,
  `codpro` varchar(20) CHARACTER SET utf8mb4 COLLATE utf8mb4_general_ci DEFAULT NULL,
  `descpro` varchar(255) CHARACTER SET utf8mb4 COLLATE utf8mb4_general_ci DEFAULT NULL,
  `data_criacao` datetime NOT NULL DEFAULT CURRENT_TIMESTAMP,
  `codu_delecao` int DEFAULT NULL,
  `data_delecao` date DEFAULT NULL,
  `prioridade` int NOT NULL DEFAULT '0',
  PRIMARY KEY (`id`)
) ENGINE=InnoDB AUTO_INCREMENT=34 DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_general_ci;

LOCK TABLES `exames_personalizados` WRITE;
INSERT INTO `exames_personalizados` VALUES
(1,1000001,'P001','Exame Fictício Personalizado','2024-01-01 10:00:00',NULL,NULL,NULL);
UNLOCK TABLES;
