using System.ComponentModel.DataAnnotations;
using Monitor.API.Models;

namespace Monitor.API.DTOs.Usuarios;

public record CriarUsuarioRequest
{
    [Required(ErrorMessage = "O nome é obrigatório.")]
    [StringLength(100, MinimumLength = 2, ErrorMessage = "O nome deve ter entre 2 e 100 caracteres.")]
    public string Nome { get; init; } = string.Empty;

    [Required(ErrorMessage = "O login é obrigatório.")]
    [RegularExpression(@"^[a-zA-Z0-9._-]{3,60}$",
        ErrorMessage = "O login deve ter 3–60 caracteres (letras, números, '.', '_' ou '-').")]
    public string Login { get; init; } = string.Empty;

    [Required(ErrorMessage = "A senha é obrigatória.")]
    [StringLength(100, MinimumLength = 6, ErrorMessage = "A senha deve ter pelo menos 6 caracteres.")]
    public string Senha { get; init; } = string.Empty;

    [EnumDataType(typeof(PerfilUsuario), ErrorMessage = "Perfil inválido. Use 'Admin' ou 'Usuario'.")]
    public PerfilUsuario Perfil { get; init; } = PerfilUsuario.Usuario;
}

public record AlterarAtivoUsuarioRequest(bool Ativo);

public record AlterarPerfilUsuarioRequest(
    [property: EnumDataType(typeof(PerfilUsuario), ErrorMessage = "Perfil inválido.")]
    PerfilUsuario Perfil);

public record RedefinirSenhaRequest
{
    [Required(ErrorMessage = "Informe a nova senha.")]
    [StringLength(100, MinimumLength = 6, ErrorMessage = "A nova senha deve ter pelo menos 6 caracteres.")]
    public string NovaSenha { get; init; } = string.Empty;
}

public record UsuarioResponse(
    int Id,
    string Nome,
    string Login,
    PerfilUsuario Perfil,
    bool Ativo,
    DateTime CriadoEm);
