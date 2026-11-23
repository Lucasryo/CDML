-- Tabela `allergies_patients`: dados FICTÍCIOS para teste (nenhum dado real).

CREATE TABLE `allergies_patients` (
  `id` int NOT NULL AUTO_INCREMENT,
  `codp` int unsigned DEFAULT NULL,
  `id_allergy` int DEFAULT NULL,
  `severity` varchar(255) CHARACTER SET utf8mb4 COLLATE utf8mb4_general_ci DEFAULT NULL,
  `description` text CHARACTER SET utf8mb4 COLLATE utf8mb4_general_ci,
  `type` enum('allergy','intolerance','celiac_disease','sensitivity','pharmacological_reaction','pseudoallergies','others') CHARACTER SET utf8mb4 COLLATE utf8mb4_general_ci DEFAULT NULL,
  `created_at` timestamp NULL DEFAULT CURRENT_TIMESTAMP,
  `updated_at` timestamp NULL DEFAULT CURRENT_TIMESTAMP ON UPDATE CURRENT_TIMESTAMP,
  `deleted_at` timestamp NULL DEFAULT NULL,
  `flag_migracao` tinyint(1) DEFAULT '0',
  `data_migracao` timestamp NULL DEFAULT NULL,
  `addedByPatient` tinyint(1) NOT NULL DEFAULT '0',
  PRIMARY KEY (`id`),
  KEY `fk_codp` (`codp`),
  KEY `fk_id_allergy` (`id_allergy`),
  CONSTRAINT `fk_codp` FOREIGN KEY (`codp`) REFERENCES `pacientes` (`codp`) ON DELETE CASCADE,
  CONSTRAINT `fk_id_allergy` FOREIGN KEY (`id_allergy`) REFERENCES `allergies` (`id`) ON DELETE CASCADE
) ENGINE=InnoDB AUTO_INCREMENT=12 DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_general_ci;

LOCK TABLES `allergies_patients` WRITE;
INSERT INTO `allergies_patients` VALUES
(1,1,11,'leve',NULL,'allergy',NULL,NULL,NULL,NULL,NULL,NULL),
(2,1,10,'leve','Manchas na pele','allergy',NULL,NULL,NULL,NULL,NULL,NULL),
(3,2,10,'leve',NULL,'allergy',NULL,NULL,'2025-01-01 10:00:00',NULL,NULL,NULL);
UNLOCK TABLES;
