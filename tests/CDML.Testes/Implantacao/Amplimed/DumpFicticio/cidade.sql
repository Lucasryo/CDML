-- Tabela `cidade`: dados FICTÍCIOS para teste (nenhum dado real).

CREATE TABLE `cidade` (
  `id` int NOT NULL AUTO_INCREMENT,
  `nome` varchar(120) CHARACTER SET utf8mb4 COLLATE utf8mb4_general_ci DEFAULT NULL,
  `estado` int DEFAULT NULL,
  PRIMARY KEY (`id`)
) ENGINE=InnoDB AUTO_INCREMENT=5572 DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_general_ci;

LOCK TABLES `cidade` WRITE;
INSERT INTO `cidade` VALUES
(3243,'Cidade Fictícia',19);
UNLOCK TABLES;
