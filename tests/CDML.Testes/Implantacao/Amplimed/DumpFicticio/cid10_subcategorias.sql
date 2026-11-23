-- Tabela `cid10_subcategorias`: dados FICTÍCIOS para teste (nenhum dado real).

CREATE TABLE `cid10_subcategorias` (
  `id_subcategoria` int NOT NULL AUTO_INCREMENT,
  `id_categoria` int DEFAULT NULL,
  `id_grupo` int DEFAULT NULL,
  `id_capitulo` int DEFAULT NULL,
  `subcat` varchar(5) CHARACTER SET utf8mb4 COLLATE utf8mb4_general_ci DEFAULT NULL,
  `classif` varchar(2) CHARACTER SET utf8mb4 COLLATE utf8mb4_general_ci DEFAULT NULL,
  `restrito_sexo` varchar(2) CHARACTER SET utf8mb4 COLLATE utf8mb4_general_ci DEFAULT NULL,
  `causa_obito` varchar(2) CHARACTER SET utf8mb4 COLLATE utf8mb4_general_ci DEFAULT NULL,
  `descricao` varchar(300) CHARACTER SET utf8mb4 COLLATE utf8mb4_general_ci DEFAULT NULL,
  `descabrev` varchar(200) CHARACTER SET utf8mb4 COLLATE utf8mb4_general_ci DEFAULT NULL,
  `refer` varchar(15) CHARACTER SET utf8mb4 COLLATE utf8mb4_general_ci DEFAULT NULL,
  `excluidos` varchar(15) CHARACTER SET utf8mb4 COLLATE utf8mb4_general_ci DEFAULT NULL,
  PRIMARY KEY (`id_subcategoria`),
  KEY `id_subcategoria` (`id_subcategoria`)
) ENGINE=InnoDB AUTO_INCREMENT=12454 DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_general_ci;

LOCK TABLES `cid10_subcategorias` WRITE;
INSERT INTO `cid10_subcategorias` VALUES
(900,NULL,NULL,NULL,'J069',NULL,NULL,NULL,'Infecção aguda das vias aéreas superiores',NULL,NULL,NULL),
(901,NULL,NULL,NULL,'R51',NULL,NULL,NULL,'Cefaleia',NULL,NULL,NULL);
UNLOCK TABLES;
