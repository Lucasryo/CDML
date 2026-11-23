-- Tabela `cancel_reasons`: dados FICTÍCIOS para teste (nenhum dado real).

CREATE TABLE `cancel_reasons` (
  `id` int NOT NULL AUTO_INCREMENT,
  `description` varchar(250) COLLATE utf8mb4_general_ci NOT NULL,
  `is_default` tinyint(1) DEFAULT '0',
  `is_active` tinyint(1) DEFAULT '1',
  `order` int NOT NULL DEFAULT '0',
  `created_at` timestamp NULL DEFAULT CURRENT_TIMESTAMP,
  `updated_at` timestamp NULL DEFAULT NULL ON UPDATE CURRENT_TIMESTAMP,
  PRIMARY KEY (`id`)
) ENGINE=InnoDB AUTO_INCREMENT=5 DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_general_ci;

LOCK TABLES `cancel_reasons` WRITE;
INSERT INTO `cancel_reasons` VALUES
(1,'Paciente desmarcou',1,1,1,NULL,NULL);
UNLOCK TABLES;
