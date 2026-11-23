-- Tabela `faturamentoentrada`: dados FICTÍCIOS para teste (nenhum dado real).

CREATE TABLE `faturamentoentrada` (
  `idfatentrada` int NOT NULL AUTO_INCREMENT,
  `descricao` varchar(200) CHARACTER SET utf8mb4 COLLATE utf8mb4_general_ci DEFAULT NULL,
  `codu` int DEFAULT NULL,
  `codp` int DEFAULT NULL,
  `idevento` int DEFAULT NULL,
  `coduni` int DEFAULT NULL,
  `datacad` date DEFAULT NULL,
  `datavenc` date DEFAULT NULL,
  `parcelas` int DEFAULT '1',
  `categoria` int DEFAULT '0',
  `situacao` varchar(30) CHARACTER SET utf8mb4 COLLATE utf8mb4_general_ci DEFAULT NULL,
  `recorrencia` int DEFAULT '0',
  `qtdrecorrencia` int DEFAULT '0',
  `centrocusto` int DEFAULT '0',
  `idparcelas` int DEFAULT '0',
  `idrecorrencia` int DEFAULT '0',
  `deleted` varchar(7) CHARACTER SET utf8mb4 COLLATE utf8mb4_general_ci DEFAULT 'false',
  `log_edicoes` text CHARACTER SET utf8mb4 COLLATE utf8mb4_general_ci,
  `finalizado` enum('true','false') CHARACTER SET utf8mb4 COLLATE utf8mb4_general_ci DEFAULT 'false',
  `nfe_repasse` varchar(100) CHARACTER SET utf8mb4 COLLATE utf8mb4_general_ci DEFAULT NULL,
  `datacomp` varchar(10) CHARACTER SET utf8mb4 COLLATE utf8mb4_general_ci DEFAULT NULL,
  PRIMARY KEY (`idfatentrada`),
  KEY `idevento` (`idevento`),
  KEY `datavenc` (`datavenc`),
  KEY `codp` (`codp`),
  KEY `deleted` (`deleted`),
  KEY `idx_faturamentoentrada_idevento_deleted` (`idevento`,`deleted`)
) ENGINE=InnoDB AUTO_INCREMENT=9571 DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_general_ci;

LOCK TABLES `faturamentoentrada` WRITE;
INSERT INTO `faturamentoentrada` VALUES
(1,'Entrada fictícia',1000001,NULL,NULL,NULL,NULL,NULL,NULL,NULL,NULL,NULL,NULL,NULL,NULL,NULL,NULL,NULL,NULL,NULL,NULL),
(2,'Entrada fictícia',1000001,NULL,NULL,NULL,NULL,NULL,NULL,NULL,NULL,NULL,NULL,NULL,NULL,NULL,NULL,NULL,NULL,NULL,NULL);
UNLOCK TABLES;
