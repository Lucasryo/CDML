-- Tabela `allergies`: dados FICTÍCIOS para teste (nenhum dado real).

CREATE TABLE `allergies` (
  `id` int NOT NULL AUTO_INCREMENT,
  `name` varchar(250) CHARACTER SET utf8mb4 COLLATE utf8mb4_general_ci NOT NULL,
  `id_category` int DEFAULT NULL,
  `create_date` timestamp NULL DEFAULT CURRENT_TIMESTAMP,
  `update_date` timestamp NULL DEFAULT NULL ON UPDATE CURRENT_TIMESTAMP,
  `is_protected` int DEFAULT '0',
  `deleted_at` timestamp NULL DEFAULT NULL,
  `flag_migracao` enum('true','false') COLLATE utf8mb4_general_ci DEFAULT 'false',
  `data_migracao` datetime DEFAULT NULL,
  PRIMARY KEY (`id`),
  KEY `fk_category` (`id_category`),
  CONSTRAINT `fk_category` FOREIGN KEY (`id_category`) REFERENCES `allergies_categories` (`id`)
) ENGINE=InnoDB AUTO_INCREMENT=176 DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_general_ci;

LOCK TABLES `allergies` WRITE;
INSERT INTO `allergies` VALUES
(10,'Penicilina',NULL,NULL,NULL,NULL,NULL,NULL,NULL),
(11,'Dipirona',NULL,NULL,NULL,NULL,NULL,NULL,NULL);
UNLOCK TABLES;
