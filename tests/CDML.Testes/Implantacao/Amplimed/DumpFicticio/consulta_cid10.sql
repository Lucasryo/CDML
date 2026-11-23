-- Tabela `consulta_cid10`: dados FICTÍCIOS para teste (nenhum dado real).

CREATE TABLE `consulta_cid10` (
  `id` int NOT NULL AUTO_INCREMENT,
  `codcon` int NOT NULL,
  `id_subcategoria` int NOT NULL,
  `id_categoria` int DEFAULT '0',
  `flag_migracao` enum('true','false') COLLATE utf8mb4_general_ci DEFAULT 'false',
  `data_migracao` datetime DEFAULT NULL,
  PRIMARY KEY (`id`),
  KEY `cidconsulta` (`id`,`codcon`,`id_subcategoria`),
  KEY `codcon` (`codcon`),
  KEY `id_subcategoria` (`id_subcategoria`),
  KEY `id_categoria` (`id_categoria`)
) ENGINE=InnoDB AUTO_INCREMENT=865 DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_general_ci;

LOCK TABLES `consulta_cid10` WRITE;
INSERT INTO `consulta_cid10` VALUES
(1,501,900,0,NULL,NULL),
(2,501,901,0,NULL,NULL);
UNLOCK TABLES;
