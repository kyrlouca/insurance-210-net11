namespace Shared.DataModels;

internal class LogTransactionModel { 
		public int ExternalId { get; set; }	
		public int TransactionId { get; set; }
		public int PensionFundId { get; set; }
		public required string ModuleCode { get; set; }
		public int ApplicableYear { get; set; }
		public int ApplicableQuarter { get; set; }
		public required string Message { get; set; }
		public DateTime TimestampCreate { get; set; }
		public int UserId { get; set; }
		public required string ProgramCode { get; set; }
		public required string ProgramAction { get; set; }
		public int InstanceId { get; set; }
		public required string MessageType { get; set; }
		public required string FileName { get; set; }
}
