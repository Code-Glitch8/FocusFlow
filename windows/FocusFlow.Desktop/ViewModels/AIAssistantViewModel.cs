using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Linq;
using System.Threading.Tasks;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using FocusFlow.Core.AI;
using FocusFlow.Core.Domain.Models;
using FocusFlow.Desktop.Services;

namespace FocusFlow.Desktop.ViewModels;

using Microsoft.Extensions.Logging;

public partial class AIAssistantViewModel : BaseViewModel
    {
        private readonly IStudyAiService _aiService;
        private readonly ISettingsService _settingsService;
        private readonly IDialogService _dialogService;
        private readonly IAnalyticsService _analyticsService;

        #region Chat State

        [ObservableProperty]
        private ObservableCollection<ChatMessageViewModel> _messages = new();

        [ObservableProperty]
        private string _inputText = "";

        [ObservableProperty]
        private bool _isLoading;

        [ObservableProperty]
        private bool _isListening;

        [ObservableProperty]
        private string _currentProvider = "FreeLLMAPI";

        [ObservableProperty]
        private double _temperature = 0.7;

        [ObservableProperty]
        private int _maxTokens = 4096;

        [ObservableProperty]
        private string _successMessage = "";

        #endregion

        #region Providers

        [ObservableProperty]
        private ObservableCollection<AIProviderViewModel> _availableProviders = new();

        [ObservableProperty]
        private AIProviderViewModel _selectedProvider;

        [ObservableProperty]
        private ObservableCollection<string> _routingModes = new() { "Auto", "Fast", "Smart", "Reliable" };

        [ObservableProperty]
        private string _selectedRoutingMode = "Auto";

        #endregion

        #region Commands

        public IAsyncRelayCommand SendMessageCommand { get; }
        public IAsyncRelayCommand NewChatCommand { get; }
        public IAsyncRelayCommand ClearHistoryCommand { get; }
        public IAsyncRelayCommand VoiceInputCommand { get; }
        public IAsyncRelayCommand AttachFileCommand { get; }
        public IAsyncRelayCommand QuickActionCommand { get; }
        public IAsyncRelayCommand SwitchProviderCommand { get; }
        public IAsyncRelayCommand RefreshProvidersCommand { get; }
        public IAsyncRelayCommand ExportChatCommand { get; }
        public IAsyncRelayCommand ImportChatCommand { get; }

        #endregion

        public AIAssistantViewModel(
            IStudyAiService aiService,
            ISettingsService settingsService,
            IDialogService dialogService,
            IAnalyticsService analyticsService,
            ILogger<AIAssistantViewModel> logger) : base(logger)
        {
            _aiService = aiService;
            _settingsService = settingsService;
            _dialogService = dialogService;
            _analyticsService = analyticsService;

            LoadProviders();
            LoadSettings();

            SendMessageCommand = new AsyncRelayCommand(SendMessageAsync, () => !IsLoading && !string.IsNullOrWhiteSpace(InputText));
            NewChatCommand = new AsyncRelayCommand(NewChatAsync);
            ClearHistoryCommand = new AsyncRelayCommand(ClearHistoryAsync);
            VoiceInputCommand = new AsyncRelayCommand(VoiceInputAsync);
            AttachFileCommand = new AsyncRelayCommand(AttachFileAsync);
            QuickActionCommand = new AsyncRelayCommand<string>(QuickActionAsync);
            SwitchProviderCommand = new AsyncRelayCommand<AIProviderViewModel>(SwitchProviderAsync);
            RefreshProvidersCommand = new AsyncRelayCommand(RefreshProvidersAsync);
            ExportChatCommand = new AsyncRelayCommand(ExportChatAsync);
            ImportChatCommand = new AsyncRelayCommand(ImportChatAsync);

            _ = InitializeAsync();
        }

        private async Task InitializeAsync()
        {
            await _aiService.InitializeAsync();
            await RefreshProvidersAsync();
        }

        private void LoadProviders()
        {
            AvailableProviders = new ObservableCollection<AIProviderViewModel>
            {
                new AIProviderViewModel
                {
                    Id = "freellmapi",
                    Name = "FreeLLMAPI",
                    Model = "auto",
                    Icon = "Server",
                    Color = "#1976D2",
                    IsLocal = true,
                    BaseUrl = "http://localhost:3001/v1",
                    SupportsStreaming = true,
                    SupportsTools = true,
                    AvgLatencyMs = 850,
                    SuccessRate = 0.98,
                    CostPer1kTokens = 0.0,
                    IsSelected = true
                },
                new AIProviderViewModel
                {
                    Id = "openai",
                    Name = "OpenAI",
                    Model = "gpt-4o",
                    Icon = "Robot",
                    Color = "#10A37F",
                    IsLocal = false,
                    BaseUrl = "https://api.openai.com/v1",
                    SupportsStreaming = true,
                    SupportsTools = true,
                    AvgLatencyMs = 1200,
                    SuccessRate = 0.99,
                    CostPer1kTokens = 0.03,
                    IsSelected = false
                },
                new AIProviderViewModel
                {
                    Id = "anthropic",
                    Name = "Anthropic",
                    Model = "claude-3-5-sonnet",
                    Icon = "Robot",
                    Color = "#D97757",
                    IsLocal = false,
                    BaseUrl = "https://api.anthropic.com",
                    SupportsStreaming = true,
                    SupportsTools = true,
                    AvgLatencyMs = 1500,
                    SuccessRate = 0.99,
                    CostPer1kTokens = 0.015,
                    IsSelected = false
                },
                new AIProviderViewModel
                {
                    Id = "google",
                    Name = "Google Gemini",
                    Model = "gemini-1.5-pro",
                    Icon = "Google",
                    Color = "#4285F4",
                    IsLocal = false,
                    BaseUrl = "https://generativelanguage.googleapis.com",
                    SupportsStreaming = true,
                    SupportsTools = true,
                    AvgLatencyMs = 1100,
                    SuccessRate = 0.97,
                    CostPer1kTokens = 0.007,
                    IsSelected = false
                },
                new AIProviderViewModel
                {
                    Id = "ollama",
                    Name = "Ollama (Local)",
                    Model = "llama3.1",
                    Icon = "ServerNetwork",
                    Color = "#000000",
                    IsLocal = true,
                    BaseUrl = "http://localhost:11434",
                    SupportsStreaming = true,
                    SupportsTools = false,
                    AvgLatencyMs = 2000,
                    SuccessRate = 0.95,
                    CostPer1kTokens = 0.0,
                    IsSelected = false
                }
            };

            SelectedProvider = AvailableProviders.FirstOrDefault(p => p.IsSelected) ?? AvailableProviders.First();
        }

        private void LoadSettings()
        {
            Temperature = _settingsService.GetValue("AI.Temperature", 0.7);
            MaxTokens = _settingsService.GetValue("AI.MaxTokens", 4096);
            SelectedRoutingMode = _settingsService.GetValue("AI.RoutingMode", "Auto");
            CurrentProvider = _settingsService.GetValue("AI.DefaultProvider", "freellmapi");

            var savedProvider = AvailableProviders.FirstOrDefault(p => p.Id == CurrentProvider);
            if (savedProvider != null)
            {
                SelectedProvider = savedProvider;
                foreach (var p in AvailableProviders)
                    p.IsSelected = p.Id == CurrentProvider;
            }
        }

        private async Task SendMessageAsync()
        {
            if (string.IsNullOrWhiteSpace(InputText) || IsLoading)
                return;

            var userMessage = InputText.Trim();
            InputText = "";
            IsLoading = true;

            // Add user message
            var userMsg = new ChatMessageViewModel
            {
                Content = userMessage,
                IsUser = true,
                Timestamp = DateTime.Now
            };
            Messages.Add(userMsg);

            try
            {
                // Show typing indicator
                var assistantMsg = new ChatMessageViewModel
                {
                    Content = "",
                    IsUser = false,
                    Timestamp = DateTime.Now,
                    IsStreaming = true
                };
                Messages.Add(assistantMsg);

                // Get AI response
                var request = new AiChatRequest
                {
                    Messages = Messages.Where(m => !m.IsStreaming).Select(m => new AiMessage
                    {
                        Role = m.IsUser ? "user" : "assistant",
                        Content = m.Content
                    }).ToList(),
                    Temperature = Temperature,
                    MaxTokens = MaxTokens,
                    Provider = SelectedProvider?.Id,
                    RoutingMode = SelectedRoutingMode,
                    BaseUrl = SelectedProvider?.BaseUrl,
                    Model = SelectedProvider?.Model,
                    ApiKey = GetProviderApiKey(SelectedProvider?.Id),
                    Stream = true
                };

                await foreach (var chunk in _aiService.StreamChatAsync(request))
                {
                    assistantMsg.Content += chunk;
                    assistantMsg.TokensUsed = (int)(assistantMsg.Content.Length / 4); // rough estimate
                }

                assistantMsg.IsStreaming = false;
                _analyticsService.TrackEvent("ai_chat_sent", new Dictionary<string, object>
                {
                    ["provider"] = SelectedProvider?.Id ?? "",
                    ["tokens"] = assistantMsg.TokensUsed
                });
            }
            catch (Exception ex)
            {
                var errorMsg = new ChatMessageViewModel
                {
                    Content = $"Error: {ex.Message}",
                    IsUser = false,
                    Timestamp = DateTime.Now,
                    IsError = true
                };
                Messages.Add(errorMsg);
                ErrorMessage = ex.Message;
            }
            finally
            {
                IsLoading = false;
            }
        }

        private string GetProviderApiKey(string? providerId)
        {
            var id = (providerId ?? string.Empty).Trim().ToLowerInvariant();
            if (string.IsNullOrWhiteSpace(id)) return string.Empty;

            var environmentName = id switch
            {
                "openai" => "OPENAI_API_KEY",
                "google" or "gemini" => "GEMINI_API_KEY",
                "anthropic" => "ANTHROPIC_API_KEY",
                "openrouter" => "OPENROUTER_API_KEY",
                _ => "FOCUSFLOW_AI_API_KEY"
            };

            var saved = _settingsService.GetValue($"AI.{id}.ApiKey", string.Empty);
            return string.IsNullOrWhiteSpace(saved)
                ? Environment.GetEnvironmentVariable(environmentName) ?? string.Empty
                : saved;
        }

        private async Task NewChatAsync()
        {
            if (Messages.Count > 0)
            {
                var confirmed = await _dialogService.ShowConfirmationAsync(
                    "New Chat",
                    "Start a new chat? Current conversation will be lost unless exported.");
                if (!confirmed) return;
            }

            Messages.Clear();
            SuccessMessage = "New chat started.";
        }

        private async Task ClearHistoryAsync()
        {
            var confirmed = await _dialogService.ShowConfirmationAsync(
                "Clear History",
                "Delete all chat history? This cannot be undone.");
            if (!confirmed) return;

            Messages.Clear();
            SuccessMessage = "Chat history cleared.";
        }

        private async Task VoiceInputAsync()
        {
            IsListening = !IsListening;
            if (IsListening)
            {
                // TODO: Start speech recognition
                // For now, simulate
                await Task.Delay(3000);
                InputText = "Create a study plan for my Physics exam next week";
                IsListening = false;
            }
        }

        private async Task AttachFileAsync()
        {
            var result = await _dialogService.ShowFileDialogAsync(new FocusFlow.Desktop.Services.FileDialogOptions
            {
                Title = "Attach File",
                Filter = "All Files|*.*"
            });

            if (result?.Success == true && !string.IsNullOrEmpty(result.FilePath))
            {
                // TODO: Process attached file
                SuccessMessage = $"Attached: {System.IO.Path.GetFileName(result.FilePath)}";
            }
        }

        private async Task QuickActionAsync(string action)
        {
            string prompt = action switch
            {
                "plan" => "Create a personalized study plan for the next 2 weeks based on my subjects and goals.",
                "breakdown" => "Break down the topic 'Quantum Mechanics' into manageable study chunks with time estimates.",
                "analyze" => "Analyze my focus statistics from the last 30 days and provide insights for improvement.",
                "tips" => "Give me 5 evidence-based study techniques for better retention and focus.",
                "motivate" => "Give me a motivational message for staying focused on my studies today.",
                "schedule" => "Optimize my weekly schedule for maximum productivity given my class timings.",
                _ => ""
            };

            if (!string.IsNullOrEmpty(prompt))
            {
                InputText = prompt;
                await SendMessageAsync();
            }
        }

        private async Task SwitchProviderAsync(AIProviderViewModel provider)
        {
            if (provider == null) return;

            foreach (var p in AvailableProviders)
                p.IsSelected = p.Id == provider.Id;

            SelectedProvider = provider;
            CurrentProvider = provider.Id;
            _settingsService.SetValue("AI.DefaultProvider", provider.Id);
            SuccessMessage = $"Switched to {provider.Name}";
        }

        private async Task RefreshProvidersAsync()
        {
            try
            {
                var status = await _aiService.GetProviderStatusAsync();
                foreach (var provider in AvailableProviders)
                {
                    if (status.TryGetValue(provider.Id, out var providerStatus))
                    {
                        provider.IsAvailable = providerStatus.IsAvailable;
                        provider.AvgLatencyMs = providerStatus.AvgLatencyMs;
                        provider.SuccessRate = providerStatus.SuccessRate;
                    }
                }
            }
            catch (Exception ex)
            {
                ErrorMessage = $"Failed to refresh providers: {ex.Message}";
            }
        }

        private async Task ExportChatAsync()
        {
            var result = await _dialogService.ShowFileDialogAsync(new FocusFlow.Desktop.Services.FileDialogOptions
            {
                Title = "Export Chat",
                Filter = "JSON Files|*.json|Text Files|*.txt",
                SaveMode = true,
                DefaultFileName = $"focusflow-chat-{DateTime.Now:yyyyMMdd}.json"
            });

            if (result?.Success == true && !string.IsNullOrEmpty(result.FilePath))
            {
                try
                {
                    var export = new
                    {
                        ExportedAt = DateTime.Now,
                        Provider = SelectedProvider?.Name,
                        Messages = Messages.Select(m => new
                        {
                            m.Content,
                            m.IsUser,
                            m.Timestamp,
                            m.TokensUsed
                        })
                    };

                    var json = System.Text.Json.JsonSerializer.Serialize(export, new System.Text.Json.JsonSerializerOptions { WriteIndented = true });
                    System.IO.File.WriteAllText(result.FilePath, json);
                    SuccessMessage = "Chat exported successfully.";
                }
                catch (Exception ex)
                {
                    ErrorMessage = $"Failed to export chat: {ex.Message}";
                }
            }
        }

        private async Task ImportChatAsync()
        {
            var result = await _dialogService.ShowFileDialogAsync(new FocusFlow.Desktop.Services.FileDialogOptions
            {
                Title = "Import Chat",
                Filter = "JSON Files|*.json"
            });

            if (result?.Success == true && !string.IsNullOrEmpty(result.FilePath))
            {
                try
                {
                    var json = System.IO.File.ReadAllText(result.FilePath);
                    var imported = System.Text.Json.JsonSerializer.Deserialize<dynamic>(json);
                    // TODO: Deserialize and add messages
                    SuccessMessage = "Chat imported successfully.";
                }
                catch (Exception ex)
                {
                    ErrorMessage = $"Failed to import chat: {ex.Message}";
                }
            }
        }

        partial void OnTemperatureChanged(double value)
        {
            _settingsService.SetValue("AI.Temperature", value);
        }

        partial void OnMaxTokensChanged(int value)
        {
            _settingsService.SetValue("AI.MaxTokens", value);
        }

        partial void OnSelectedRoutingModeChanged(string value)
        {
            _settingsService.SetValue("AI.RoutingMode", value);
        }
    }

    public class ChatMessageViewModel : ObservableObject
    {
        public string Content { get; set; } = "";
        public bool IsUser { get; set; }
        public DateTime Timestamp { get; set; } = DateTime.Now;
        public bool IsStreaming { get; set; }
        public bool IsError { get; set; }
        public int TokensUsed { get; set; }
    }

    public class AIProviderViewModel : ObservableObject
    {
        public string Id { get; set; } = "";
        public string Name { get; set; } = "";
        public string Model { get; set; } = "";
        public string Icon { get; set; } = "";
        public string Color { get; set; } = "";
        public bool IsLocal { get; set; }
        public string BaseUrl { get; set; } = "";
        public bool SupportsStreaming { get; set; }
        public bool SupportsTools { get; set; }
        public bool IsAvailable { get; set; } = true;
        public int AvgLatencyMs { get; set; }
        public double SuccessRate { get; set; }
        public double CostPer1kTokens { get; set; }
        public bool IsSelected { get; set; }
    }