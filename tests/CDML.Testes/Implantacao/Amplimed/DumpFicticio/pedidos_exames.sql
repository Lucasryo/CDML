-- Tabela `pedidos_exames`: dados FICTÍCIOS para teste (nenhum dado real).

CREATE TABLE `pedidos_exames` (
  `id_pedido` int NOT NULL AUTO_INCREMENT,
  `codp` int NOT NULL,
  `codcon` int DEFAULT NULL,
  `codconvenio` int DEFAULT NULL,
  `codu_criacao` int NOT NULL DEFAULT '0',
  `observacao_pedido` text CHARACTER SET utf8mb4 COLLATE utf8mb4_general_ci,
  `data_criacao` datetime NOT NULL DEFAULT CURRENT_TIMESTAMP,
  `codu_delecao` int DEFAULT NULL,
  `data_delecao` date DEFAULT NULL,
  `indicacoes_clinicas` text CHARACTER SET utf8mb4 COLLATE utf8mb4_general_ci,
  PRIMARY KEY (`id_pedido`)
) ENGINE=InnoDB AUTO_INCREMENT=530 DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_general_ci;

LOCK TABLES `pedidos_exames` WRITE;
INSERT INTO `pedidos_exames` VALUES
(1,1,501,2,1000001,NULL,'2025-03-10 09:25:00',NULL,NULL,'Check-up fictício'),
(2,1,501,NULL,1000001,NULL,'2025-03-10 09:26:00',1000001,'2025-03-11',NULL),
(3,1,501,NULL,1000001,NULL,'2025-03-10 09:27:00',NULL,NULL,''),
(4,1,501,NULL,1000001,NULL,'2025-03-10 09:28:00',NULL,NULL,NULL);
UNLOCK TABLES;
