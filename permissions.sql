CREATE USER [VivendiSyncer] FOR LOGIN [NT-AUTORITÄT\SYSTEM] WITH DEFAULT_SCHEMA=[dbo]
GO
GRANT CONNECT TO [VivendiSyncer] AS [dbo]
GO

GRANT SELECT ON [dbo].[BENUTZER] ([Z_BN]) TO [VivendiSyncer] AS [dbo]
GO
GRANT SELECT ON [dbo].[BENUTZER] ([Benutzer]) TO [VivendiSyncer] AS [dbo]
GO
GRANT SELECT ON [dbo].[BENUTZER] ([Inaktiv]) TO [VivendiSyncer] AS [dbo]
GO
