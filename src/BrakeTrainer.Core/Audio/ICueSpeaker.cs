namespace BrakeTrainer.Core.Audio;

/// <summary>Quem fala as frases. A implementação real usa o motor de voz do Windows; testes usam um falso.</summary>
public interface ICueSpeaker
{
    /// <param name="text">Texto a falar.</param>
    /// <param name="interrupt">Se verdadeiro, interrompe a fala em andamento.</param>
    void Speak(string text, bool interrupt);
}
