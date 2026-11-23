-- Tabela `pedidos_exames_resultados`: dados FICTÍCIOS para teste (nenhum dado real).

CREATE TABLE `pedidos_exames_resultados` (
  `id_resultado` int NOT NULL AUTO_INCREMENT,
  `id_exame` int NOT NULL,
  `id_pedido` int NOT NULL,
  `id_guia` int DEFAULT '0',
  `data_resultado` date DEFAULT NULL,
  `codpro` varchar(20) CHARACTER SET utf8mb4 COLLATE utf8mb4_general_ci DEFAULT NULL,
  `resultado_numerico` decimal(10,2) DEFAULT NULL,
  `resultado_texto` text CHARACTER SET utf8mb4 COLLATE utf8mb4_general_ci,
  `resultado_anexo` varchar(255) CHARACTER SET utf8mb4 COLLATE utf8mb4_general_ci DEFAULT NULL,
  `codu_criacao` int NOT NULL DEFAULT '0',
  `data_criacao` datetime NOT NULL DEFAULT CURRENT_TIMESTAMP,
  `codu_atualizacao` int NOT NULL DEFAULT '0',
  `data_atualizacao` timestamp NOT NULL DEFAULT CURRENT_TIMESTAMP ON UPDATE CURRENT_TIMESTAMP,
  `codu_delecao` int NOT NULL DEFAULT '0',
  `data_delecao` date DEFAULT NULL,
  PRIMARY KEY (`id_resultado`)
) ENGINE=InnoDB AUTO_INCREMENT=607 DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_general_ci;

LOCK TABLES `pedidos_exames_resultados` WRITE;
INSERT INTO `pedidos_exames_resultados` VALUES
(1,1,1,NULL,'2025-03-20','40304361',13.5,NULL,NULL,NULL,'2025-03-20 10:00:00',NULL,NULL,NULL,NULL),
(2,2,1,NULL,'2025-03-20','P001',NULL,'Normal',NULL,NULL,'2025-03-20 10:00:00',NULL,NULL,NULL,NULL);
UNLOCK TABLES;
